# Repository instructions

The plugin targets .NET 9 and references Jellyfin 10.11.6. Use .NET 10 for the solution, tests and developer tooling. Follow the commands in [Testing and deployment](docs/TESTING_AND_DEPLOYMENT.md).

Preserve the native path for unrelated Jellyfin requests and the behavior of configured Proxy and Direct instances. RemoteAdaptive must fail closed outside the explicit per-instance web token-delivery opt-in. Only an authorized PlaybackInfo response may carry an opted-in non-admin remote account access token in constructed media URLs. Keep raw playback information, usernames, passwords and credentials out of mirrors, admin responses and logs.

Use mocked remotes and isolated fixtures during development. Production deployment and client-device testing are separate exercises.
