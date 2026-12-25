// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "SSHeer",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .library(name: "TunnelCore", targets: ["TunnelCore"]),
        .executable(name: "SSHeer", targets: ["SSHeer"])
    ],
    targets: [
        .target(
            name: "TunnelCore",
            path: "Sources/TunnelCore"
        ),
        .executableTarget(
            name: "SSHeer",
            dependencies: ["TunnelCore"],
            path: "Sources/SSHeer"
        ),
        .testTarget(
            name: "TunnelCoreTests",
            dependencies: ["TunnelCore"],
            path: "Tests/TunnelCoreTests"
        )
    ],
    swiftLanguageVersions: [.v5]
)
