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
    "update.json"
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

  return { output: `${result.stdout ?? ""}\n${result.stderr ?? ""}`, status: result.status };
}

// Evaluates a semantic-release dry-run result. Three outcomes:
//  - version:      a release-worthy change exists and the next version is known
//  - skip:         the dry-run completed successfully but no release-worthy change exists
//                  (only docs/chore/refactor/test/ci/plan commits since the last tag) -
//                  the caller must skip packaging and publishing gracefully instead of
//                  failing the pipeline, because integration branches receive pushes
//                  without release-worthy commits as a matter of course
//  - hard failure: the dry-run itself failed (auth, configuration, git errors) - throw
export function evaluateDryRunResult({ output, status }) {
  const version = parseNextReleaseVersion(output);
  if (version) {
    return { kind: "version", version };
  }

  if (status === 0) {
    return { kind: "skip" };
  }

  return { kind: "error" };
}

export function resolveNextVersion(extraArgs = []) {
  const result = evaluateDryRunResult(runSemanticReleaseDryRun(extraArgs));
  if (result.kind !== "version") {
    throw new Error("semantic-release did not resolve a next release version (no release-worthy change since the last tag?).");
  }

  return result.version;
}

export function main(environment = process.env) {
  const result = evaluateDryRunResult(runSemanticReleaseDryRun());
  if (result.kind === "error") {
    throw new Error("semantic-release dry-run failed; see the output above for the underlying error.");
  }

  const outputFile = environment.GITHUB_OUTPUT;
  if (result.kind === "skip") {
    console.log("No release-worthy change since the last tag; skipping release gracefully.");
    if (outputFile) {
      appendFileSync(outputFile, "skip=true\n");
    }
    return;
  }

  const version = result.version;
  const tag = `v${version}`;
  console.log(`Resolved next release version: ${version} (tag ${tag})`);

  if (outputFile) {
    appendFileSync(outputFile, `version=${version}\ntag=${tag}\nskip=false\n`);
  }
}

const isMainModule = process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1];
if (isMainModule) {
  main();
}
