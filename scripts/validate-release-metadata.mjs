import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

// Validates the package-internal release-metadata.json contract (AC 1.4):
// schemaVersion, productName, version, commitSha, buildUtc, runtimeIdentifier,
// packageFormat, updateChannel - all mandatory.

export const RELEASE_METADATA_REQUIRED_FIELDS = [
  "schemaVersion",
  "productName",
  "version",
  "commitSha",
  "buildUtc",
  "runtimeIdentifier",
  "packageFormat",
  "updateChannel"
];

export function validateReleaseMetadata(metadata) {
  const problems = [];
  for (const field of RELEASE_METADATA_REQUIRED_FIELDS) {
    if (typeof metadata?.[field] !== "string" || metadata[field].trim() === "") {
      problems.push(`missing or empty mandatory field '${field}'`);
    }
  }

  if (typeof metadata?.buildUtc === "string" && metadata.buildUtc.trim() !== "" && Number.isNaN(Date.parse(metadata.buildUtc))) {
    problems.push("field 'buildUtc' is not a valid ISO timestamp");
  }

  if (typeof metadata?.runtimeIdentifier === "string"
    && metadata.runtimeIdentifier !== ""
    && !/^(win|linux)-x64$/.test(metadata.runtimeIdentifier)) {
    problems.push(`field 'runtimeIdentifier' has unexpected value '${metadata.runtimeIdentifier}'`);
  }

  if (typeof metadata?.packageFormat === "string" && metadata.packageFormat !== "" && metadata.packageFormat !== "zip") {
    problems.push(`field 'packageFormat' has unexpected value '${metadata.packageFormat}'`);
  }

  return problems;
}

export function validateReleaseMetadataFile(path) {
  let parsed;
  try {
    parsed = JSON.parse(readFileSync(path, "utf8"));
  } catch (error) {
    return [`cannot read or parse '${path}': ${error.message}`];
  }

  return validateReleaseMetadata(parsed);
}

export function main(argv = process.argv.slice(2)) {
  if (argv.length === 0) {
    console.error("Usage: node scripts/validate-release-metadata.mjs <path-to-release-metadata.json> [...]");
    process.exit(2);
  }

  let failed = false;
  for (const path of argv) {
    const problems = validateReleaseMetadataFile(path);
    if (problems.length > 0) {
      failed = true;
      console.error(`INVALID ${path}:`);
      for (const problem of problems) {
        console.error(`  - ${problem}`);
      }
    } else {
      console.log(`VALID ${path}`);
    }
  }

  if (failed) {
    process.exit(1);
  }
}

const isMainModule = process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1];
if (isMainModule) {
  main();
}
