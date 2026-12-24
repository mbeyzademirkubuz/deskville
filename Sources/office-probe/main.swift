import Foundation
import OfficeCore

// Ofisin gördüğü durumu JSON basar. `--watch`: değiştikçe tekrar basar.
let encoder = JSONEncoder()
encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
let reader = OfficeReader()
let watch = CommandLine.arguments.contains("--watch")
var previous: [OfficeAgent]?

repeat {
    let agents = reader.snapshot()
    if agents != previous, let data = try? encoder.encode(agents) {
        print(String(decoding: data, as: UTF8.self))
        fflush(stdout)
        previous = agents
    }
    if watch { Thread.sleep(forTimeInterval: 1) }
} while watch
