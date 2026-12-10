module.exports = {
  branches: ["main"],
  tagFormat: "v${version}",
  plugins: [
    "@semantic-release/commit-analyzer",
    "@semantic-release/release-notes-generator",
    [
      "@semantic-release/github",
      {
        assets: [
          {
            path: "artifacts/release-assets/*.zip",
            label: "Windows x64 client v<%= nextRelease.version %>"
          }
        ]
      }
    ]
  ]
};
