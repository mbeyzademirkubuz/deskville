// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "AgentsOffice",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "OfficeCore"),
        .executableTarget(name: "office-probe", dependencies: ["OfficeCore"]),
        .executableTarget(name: "AgentsOffice", dependencies: ["OfficeCore"]),
        .testTarget(name: "OfficeCoreTests", dependencies: ["OfficeCore"]),
    ]
)
