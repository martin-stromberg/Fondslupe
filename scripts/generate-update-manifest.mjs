import { createHash } from "node:crypto";
import { readFileSync, statSync, writeFileSync } from "node:fs";
import { basename, resolve } from "node:path";
import { fileURLToPath } from "node:url";

// msTools.Updater-compatible update manifest generator for Fondslupe.
//
// Contract (verified against the packaging/release automation of this repository, see
// docs/installation/installation.md - the exact field structure is fixed there and must not
// be guessed from consumer behavior):
//   schemaVersion, productName, version, channel, prerelease, publishedAtUtc,
//   assets[]: { runtimeIdentifier, assetName, assetUrl, sha256, sizeBytes }
// Missing or inconsistent mandatory fields abort generation with a non-zero exit - the
// release must fail loudly instead of publishing a corrupt manifest.

export const MANIFEST_SCHEMA_VERSION = "1";
export const PRODUCT_NAME = "Fondslupe";

const platforms = [
  { runtimeIdentifier: "win-x64" },
  { runtimeIdentifier: "linux-x64" }
];

export function releaseAssetName(version, runtimeIdentifier) {
  return `Fondslupe-v${version}-${runtimeIdentifier}.zip`;
}

export function sha256File(path) {
  const data = statSync(path);
  if (!data.isFile() || data.size <= 0) {
    throw new Error(`Release asset '${path}' is missing or empty.`);
  }

  const hash = createHash("sha256");
  hash.update(readFileSync(path));
  return hash.digest("hex");
}

function assertMandatoryString(value, field) {
  if (typeof value !== "string" || value.trim() === "") {
    throw new Error(`Mandatory manifest field '${field}' is missing or empty.`);
  }
}

export function validateUpdateManifest(manifest) {
  const problems = [];

  const requireString = (value, field) => {
    if (typeof value !== "string" || value.trim() === "") {
      problems.push(`missing or empty mandatory field '${field}'`);
    }
  };

  requireString(manifest?.schemaVersion, "schemaVersion");
  requireString(manifest?.productName, "productName");
  requireString(manifest?.version, "version");
  requireString(manifest?.channel, "channel");
  if (typeof manifest?.prerelease !== "boolean") {
    problems.push("missing or non-boolean mandatory field 'prerelease'");
  }
  if (!manifest?.publishedAtUtc || Number.isNaN(Date.parse(manifest.publishedAtUtc))) {
    problems.push("missing or invalid mandatory field 'publishedAtUtc'");
  }

  const assets = manifest?.assets;
  if (!Array.isArray(assets) || assets.length === 0) {
    problems.push("missing or empty mandatory field 'assets'");
  } else {
    const runtimes = new Set(assets.map((asset) => asset?.runtimeIdentifier));
    for (const required of platforms.map((p) => p.runtimeIdentifier)) {
      if (!runtimes.has(required)) {
        problems.push(`missing asset for runtime '${required}'`);
      }
    }
    for (const [index, asset] of assets.entries()) {
      const where = `assets[${index}]`;
      requireString(asset?.runtimeIdentifier, `${where}.runtimeIdentifier`);
      requireString(asset?.assetName, `${where}.assetName`);
      if (typeof asset?.assetUrl !== "string" || !asset.assetUrl.startsWith("https://")) {
        problems.push(`missing or non-https mandatory field '${where}.assetUrl'`);
      }
      if (typeof asset?.sha256 !== "string" || !/^[0-9a-f]{64}$/.test(asset.sha256)) {
        problems.push(`missing or malformed mandatory field '${where}.sha256'`);
      }
      if (typeof asset?.sizeBytes !== "number" || !(asset.sizeBytes > 0)) {
        problems.push(`missing or invalid mandatory field '${where}.sizeBytes'`);
      }
    }
  }

  return problems;
}

export function createUpdateManifest({
  version,
  publishedAt,
  repository,
  tag,
  channel,
  prerelease,
  assetDirectory = process.cwd()
}) {
  assertMandatoryString(version, "version");
  if (!publishedAt || Number.isNaN(Date.parse(publishedAt))) {
    throw new Error("publishedAt must be a valid ISO timestamp.");
  }
  if (!/^[^/\s]+\/[^/\s]+$/.test(repository ?? "")) {
    throw new Error("repository must be in owner/name format.");
  }
  assertMandatoryString(channel, "channel");
  if (typeof prerelease !== "boolean") {
    throw new Error("prerelease must be a boolean.");
  }

  const resolvedTag = tag || `v${version}`;
  const assets = platforms.map((item) => {
    const assetName = releaseAssetName(version, item.runtimeIdentifier);
    const assetPath = resolve(assetDirectory, assetName);
    const sizeBytes = statSync(assetPath).size;
    const sha256 = sha256File(assetPath);
    return {
      runtimeIdentifier: item.runtimeIdentifier,
      assetName,
      assetUrl: `https://github.com/${repository}/releases/download/${resolvedTag}/${assetName}`,
      sha256,
      sizeBytes
    };
  });

  const manifest = {
    schemaVersion: MANIFEST_SCHEMA_VERSION,
    productName: PRODUCT_NAME,
    version,
    channel,
    prerelease,
    publishedAtUtc: publishedAt,
    assets
  };

  const problems = validateUpdateManifest(manifest);
  if (problems.length > 0) {
    throw new Error(`Generated update manifest is inconsistent: ${problems.join("; ")}`);
  }

  return manifest;
}

export function writeUpdateManifest({ outputPath = "update-manifest.json", ...input }) {
  const manifest = createUpdateManifest(input);
  writeFileSync(outputPath, `${JSON.stringify(manifest, null, 2)}\n`, "utf8");
  return outputPath;
}

export function main(environment = process.env) {
  const outputPath = environment.UPDATE_MANIFEST_PATH ?? "update-manifest.json";
  const publishedAt = environment.RELEASE_PUBLISHED_AT?.trim() || new Date().toISOString();
  writeUpdateManifest({
    outputPath,
    version: environment.RELEASE_VERSION,
    publishedAt,
    repository: environment.GITHUB_REPOSITORY,
    tag: environment.RELEASE_TAG,
    channel: environment.RELEASE_CHANNEL,
    prerelease: environment.RELEASE_PRERELEASE === "true",
    assetDirectory: environment.RELEASE_ASSET_DIRECTORY ?? process.cwd()
  });
  console.log(`Wrote ${basename(outputPath)}`);
}

const isMainModule = process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1];
if (isMainModule) {
  main();
}
