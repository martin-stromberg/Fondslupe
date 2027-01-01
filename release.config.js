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

// Pre-release chains (binding, see docs/installation/installation.md):
//  - staging            -> X.Y.Z-rc.N          (integration verification chain)
//  - projekt/fondslupe  -> X.Y.Z-rc-projekt.N  (project chain consumed by productive installations)
//
// The prerelease identifier "rc-projekt" is a single semver identifier (no dot), because
// semantic-release matches a branch's own tags via prerelease-array element equality.
// Chain isolation is guaranteed by semantic-release's tag filtering: a tag only counts
// towards a prerelease branch when one of its prerelease identifiers equals the branch's
// prerelease name exactly, so rc-projekt tags never influence the staging rc counter and
// vice versa. For updaters (msTools.Updater) "rc-projekt" sorts after "rc" at equal base
// version, so project-chain releases are always accepted as newer than same-base staging
// releases, while staging releases never trigger a cross-chain downgrade.
module.exports = {
  branches: [
    "main",
    { name: "staging", prerelease: "rc" },
    { name: "projekt/fondslupe", prerelease: "rc-projekt", channel: "projekt" }
  ],
  tagFormat: "v${version}",
  plugins: process.env.RESOLVE_DRY_RUN === "true" ? dryRunPlugins : releasePlugins
};
