#import <AppKit/AppKit.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/event.h>
#include <unistd.h>

static BOOL WaitForExit(pid_t parent) {
    int queue = kqueue();
    if (queue < 0) return NO;
    struct kevent event;
    EV_SET(&event, parent, EVFILT_PROC, EV_ADD | EV_ONESHOT, NOTE_EXIT, 0, NULL);
    struct timespec limit = {30, 0};
    int result = kevent(queue, &event, 1, &event, 1, &limit);
    int failure = errno;
    close(queue);
    return (result == 1 && !(event.flags & EV_ERROR)) ||
        (result < 0 && failure == ESRCH) ||
        (result == 1 && (event.flags & EV_ERROR) && event.data == ESRCH);
}

static BOOL LaunchApp(NSString *path) {
    NSWorkspaceOpenConfiguration *config = [NSWorkspaceOpenConfiguration configuration];
    config.createsNewApplicationInstance = YES;
    __block BOOL done = NO;
    __block NSRunningApplication *running = nil;
    [NSWorkspace.sharedWorkspace openApplicationAtURL:[NSURL fileURLWithPath:path]
        configuration:config completionHandler:^(NSRunningApplication *app, NSError *error) {
            running = app;
            done = YES;
        }];
    NSDate *limit = [NSDate dateWithTimeIntervalSinceNow:25];
    while (limit.timeIntervalSinceNow > 0 && (!done || (running && !running.finishedLaunching && !running.terminated))) {
        [NSRunLoop.currentRunLoop runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.1]];
    }
    if (!running || running.terminated) return NO;
    if (!running.finishedLaunching) [running terminate];
    return running.finishedLaunching;
}

int main(int argc, const char *argv[]) {
    @autoreleasepool {
        if (argc != 4 || geteuid() == 0) return 1;
        pid_t parent = (pid_t)strtol(argv[1], NULL, 10);
        if (parent <= 1) return 1;
        NSString *installed = [[NSFileManager defaultManager] stringWithFileSystemRepresentation:argv[2] length:strlen(argv[2])];
        NSString *candidate = [[NSFileManager defaultManager] stringWithFileSystemRepresentation:argv[3] length:strlen(argv[3])];
        NSString *stage = candidate.stringByDeletingLastPathComponent;
        if (![stage.lastPathComponent hasPrefix:@".mac-update-"] ||
            ![stage.stringByDeletingLastPathComponent isEqualToString:installed.stringByDeletingLastPathComponent] ||
            ![[installed.pathExtension lowercaseString] isEqualToString:@"app"] ||
            ![[candidate.pathExtension lowercaseString] isEqualToString:@"app"]) return 1;
        if (!WaitForExit(parent)) {
            [NSFileManager.defaultManager removeItemAtPath:stage error:NULL];
            return 1;
        }

        const char *old = installed.fileSystemRepresentation;
        const char *next = candidate.fileSystemRepresentation;
        if (renamex_np(old, next, RENAME_SWAP) != 0) {
            perror("macOS update swap");
            [NSFileManager.defaultManager removeItemAtPath:stage error:NULL];
            LaunchApp(installed);
            return 1;
        }
        if (!LaunchApp(installed)) {
            if (renamex_np(old, next, RENAME_SWAP) == 0) {
                [NSFileManager.defaultManager removeItemAtPath:stage error:NULL];
                LaunchApp(installed);
            } else {
                perror("macOS update rollback");
            }
            return 1;
        }
        [NSFileManager.defaultManager removeItemAtPath:stage error:NULL];
        return 0;
    }
}
