const path = require("node:path");

// semantic-release configuration for Fondslupe.
// Convention (binding, see project plan): feat -> minor, fix/perf -> patch,
// breaking -> major, docs/chore/plan/refactor/test/ci -> no version bump.
const releaseRules = [
  { breaking: true, release: "major" },
  { type: "feat", release: "minor" },
  { type: "fix", release: "patch" },
  { type: "perf", release: "patch" },
  { type: "docs", release: false },
  { type: "refactor", release: false },
  { type: "chore", release: false },
  { type: "plan", release: false },
  { type: "test", release: false },
  { type: "ci", release: false }
];

const releaseAssetPaths = (process.env.RELEASE_ASSET_PATHS ?? "")
  .split(/[;\n]/)
  .map((value) => value.trim())
  .filter(Boolean);
const releaseManifestPath = process.env.RELEASE_MANIFEST_PATH;
const releaseAssets = [...releaseAssetPaths, releaseManifestPath]
  .filter(Boolean)
  .map((assetPath) => ({ path: assetPath, name: path.basename(assetPath) }));

const releasePlugins = [
  [
    "@semantic-release/commit-analyzer",
    {
      preset: "conventionalcommits",
      releaseRules
    }
  ],
  "./scripts/verify-release-version.cjs",
  [
    "@semantic-release/release-notes-generator",
    {
      preset: "conventionalcommits"
    }
  ],
  [
    "@semantic-release/github",
    {
      assets: releaseAssets,
      successComment: false,
      failComment: false
    }
  ]
];

const dryRunPlugins = [
  [
    "@semantic-release/commit-analyzer",
    {
      preset: "conventionalcommits",
      releaseRules
    }
  ]
];

// RC version determination for staging lives in staging-ci.yml, which invokes
// semantic-release with a --branches override against this same config.
module.exports = {
  branches: ["main", { name: "staging", prerelease: "rc" }],
  tagFormat: "v${version}",
  plugins: process.env.RESOLVE_DRY_RUN === "true" ? dryRunPlugins : releasePlugins
};
