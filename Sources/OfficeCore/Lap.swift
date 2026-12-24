import Foundation

/// İki bakış arasında geçen süre. Mac uykudayken geçen süre sayılmaz.
struct Lap {
    static let longest = 5_000.0
    private var last: Double?

    /// `now` ms; ilk bakışta 0 döner.
    mutating func tick(_ now: Double) -> Double {
        defer { last = now }
        return min(max(0, now - (last ?? now)), Self.longest)
    }
}
