import Foundation

// This binary alone opts into cleartext transport. Revalidate the user's
// consent, URL, headers and body before making exactly one HTTP POST.
let response: HTTPTranslationReply
do {
  let input = try FileHandle.standardInput.readToEnd() ?? Data()
  let job = try JSONDecoder().decode(HTTPTranslationJob.self, from: input)
  let request = try job.profile.request(job.text)
  guard request.url?.scheme?.lowercased() == "http" else {
    throw TranslationError("独立翻译进程只处理 HTTP 请求。")
  }
  let result = try await job.profile.translate(job.text)
  response = HTTPTranslationReply(result: result)
} catch {
  response = HTTPTranslationReply(error: error.localizedDescription)
}
try FileHandle.standardOutput.write(contentsOf: JSONEncoder().encode(response))
