import { spawnSync } from "node:child_process";
import { appendFileSync } from "node:fs";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

// Resolves the version semantic-release will publish next, without publishing anything.
// Needed because the release ZIPs embed the version in their file names and in
// release-metadata.json, so packaging must happen before the actual release step.

const NEXT_RELEASE_PATTERN = /The next release version is\s+(\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?)/i;
const VERSION_PATTERN = /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$/;

export function parseManualTag(tagName) {
  if (!tagName?.startsWith("v")) {
    throw new Error(`Expected a vX.Y.Z tag, received '${tagName ?? ""}'.`);
  }

  const version = tagName.slice(1);
  if (!VERSION_PATTERN.test(version)) {
    throw new Error(`Tag '${tagName}' is not a valid vX.Y.Z release tag.`);
  }

  return version;
}

export function parseNextReleaseVersion(output) {
  const normalizedOutput = output.replace(/\u001B\[[0-?]*[ -/]*[@-~]/g, "");
  const match = normalizedOutput.match(NEXT_RELEASE_PATTERN);
  return match?.[1] ?? null;
}

export function releaseAssetName(version, runtimeIdentifier = "win-x64") {
  return `Fondslupe-v${version}-${runtimeIdentifier}.zip`;
}

export function expectedReleaseAssetNames(version) {
  return [
    releaseAssetName(version, "win-x64"),
    releaseAssetName(version, "linux-x64"),
    "update-manifest.json"
  ];
}

export function releaseHasExpectedAssets(release, version) {
  const assets = release?.assets ?? [];
  return expectedReleaseAssetNames(version).every((assetName) =>
    assets.some((asset) => asset.name === assetName && asset.state === "uploaded" && asset.size > 0)
  );
}

function runSemanticReleaseDryRun(extraArgs = []) {
  const binary = resolve("node_modules", "semantic-release", "bin", "semantic-release.js");
  const result = spawnSync(process.execPath, [binary, "--dry-run", ...extraArgs], {
    encoding: "utf8",
    env: { ...process.env, CI: "true", RESOLVE_DRY_RUN: "true" },
    stdio: ["ignore", "pipe", "pipe"]
  });

  return `${result.stdout ?? ""}\n${result.stderr ?? ""}`;
}

export function resolveNextVersion(extraArgs = []) {
  const output = runSemanticReleaseDryRun(extraArgs);
  const version = parseNextReleaseVersion(output);
  if (!version) {
    throw new Error("semantic-release did not resolve a next release version (no release-worthy change since the last tag?).");
  }

  return version;
}

export function main(environment = process.env) {
  const version = resolveNextVersion();
  const tag = `v${version}`;
  console.log(`Resolved next release version: ${version} (tag ${tag})`);

  const outputFile = environment.GITHUB_OUTPUT;
  if (outputFile) {
    appendFileSync(outputFile, `version=${version}\ntag=${tag}\n`);
  }
}

const isMainModule = process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1];
if (isMainModule) {
  main();
}
