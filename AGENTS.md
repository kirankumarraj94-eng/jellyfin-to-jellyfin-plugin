# Repository instructions

The plugin targets .NET 9 and references Jellyfin 10.11.6. Use .NET 10 for the solution, tests and developer tooling. Follow the commands in [Testing and deployment](docs/TESTING_AND_DEPLOYMENT.md).

Preserve the native path for unrelated Jellyfin requests and the behavior of configured Proxy and Direct instances. RemoteAdaptive must fail closed until it can deliver directly to supported clients under media-scoped authorization. Keep raw remote playback information, account tokens and passwords out of client responses, manifests, STRM files and playback logs.

Use mocked remotes and isolated fixtures during development. Production deployment and client-device testing are separate exercises.
