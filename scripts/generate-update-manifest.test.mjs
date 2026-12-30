import { mkdtempSync, writeFileSync, rmSync, readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test, after } from "node:test";
import assert from "node:assert/strict";
import {
  createUpdateManifest,
  validateUpdateManifest,
  writeUpdateManifest,
  releaseAssetName,
  sha256File,
  MANIFEST_FILE_NAME
} from "./generate-update-manifest.mjs";
import { validateUpdateManifestSchema } from "./validate-update-manifest-schema.mjs";

const tempDirs = [];
after(() => {
  for (const dir of tempDirs) {
    rmSync(dir, { recursive: true, force: true });
  }
});

function makeAssetDirectory(version, { omitLinux = false, emptyFile = false } = {}) {
  const dir = mkdtempSync(join(tmpdir(), "fondslupe-manifest-test-"));
  tempDirs.push(dir);
  for (const rid of ["win-x64", "linux-x64"]) {
    if (omitLinux && rid === "linux-x64") {
      continue;
    }
    const name = releaseAssetName(version, rid);
    writeFileSync(join(dir, name), emptyFile ? "" : `fake-zip-content-${rid}`);
  }
  return dir;
}

const baseInput = {
  version: "1.2.3",
  releaseNotes: "Release notes for contract verification",
  publishedAt: "2026-01-01T00:00:00.000Z",
  repository: "martin-stromberg/Fondslupe",
  tag: "v1.2.3"
};

test("valid manifest follows the verified msTools.Updater GitHub contract", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });

  assert.deepEqual(Object.keys(manifest), ["version", "releaseNotes", "publishedAt", "assets"]);
  assert.equal(manifest.version, "1.2.3");
  assert.equal(manifest.releaseNotes, baseInput.releaseNotes);
  assert.equal(manifest.publishedAt, baseInput.publishedAt);
  assert.equal(manifest.schemaVersion, undefined);
  assert.equal(manifest.productName, undefined);
  assert.equal(manifest.channel, undefined);
  assert.equal(manifest.prerelease, undefined);
  assert.equal(manifest.assets.length, 2);
  assert.deepEqual(manifest.assets.map((asset) => [asset.platform, asset.runtimeIdentifier]), [
    ["windows", "win-x64"],
    ["linux", "linux-x64"]
  ]);
  for (const asset of manifest.assets) {
    assert.deepEqual(Object.keys(asset), ["platform", "runtimeIdentifier", "assetName", "assetUrl", "sha256", "sizeBytes"]);
    assert.match(asset.assetName, /^Fondslupe-v1\.2\.3-(win|linux)-x64\.zip$/);
    assert.match(asset.assetUrl, /^https:\/\/github\.com\/martin-stromberg\/Fondslupe\/releases\/download\/v1\.2\.3\//);
    assert.match(asset.sha256, /^[0-9a-f]{64}$/);
    assert.ok(asset.sizeBytes > 0);
  }

  assert.deepEqual(validateUpdateManifest(manifest), []);
});

test("generator writes update.json by default", () => {
  const dir = makeAssetDirectory("1.2.3");
  const outputPath = join(dir, MANIFEST_FILE_NAME);
  const written = writeUpdateManifest({ ...baseInput, assetDirectory: dir, outputPath });
  const manifest = JSON.parse(readFileSync(written, "utf8"));
  assert.equal(written, outputPath);
  assert.equal(manifest.version, "1.2.3");
});

test("valid manifest passes true JSON Schema validation", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });
  assert.deepEqual(validateUpdateManifestSchema(manifest), []);
});

test("JSON Schema validation rejects contract deviations", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });

  const oldFormat = { ...manifest, schemaVersion: "1", productName: "Fondslupe" };
  assert.ok(validateUpdateManifestSchema(oldFormat).length > 0);

  const missingNotes = { ...manifest };
  delete missingNotes.releaseNotes;
  assert.ok(validateUpdateManifestSchema(missingNotes).some((p) => p.includes("releaseNotes")));

  const missingWindows = { ...manifest, assets: manifest.assets.filter((asset) => asset.platform !== "windows") };
  assert.ok(validateUpdateManifestSchema(missingWindows).length > 0);

  const wrongPlatform = {
    ...manifest,
    assets: manifest.assets.map((asset, index) => index === 0 ? { ...asset, platform: "win" } : asset)
  };
  assert.ok(validateUpdateManifestSchema(wrongPlatform).length > 0);
});

test("missing sha256 (empty asset content scenario) is caught by hash of empty/missing file", () => {
  const dir = makeAssetDirectory("1.2.3", { emptyFile: true });
  assert.throws(() => createUpdateManifest({ ...baseInput, assetDirectory: dir }), /missing or empty/);
});

test("missing linux asset fails generation hard", () => {
  const dir = makeAssetDirectory("1.2.3", { omitLinux: true });
  assert.throws(() => createUpdateManifest({ ...baseInput, assetDirectory: dir }));
});

test("missing version fails generation hard", () => {
  const dir = makeAssetDirectory("1.2.3");
  assert.throws(() => createUpdateManifest({ ...baseInput, version: "", assetDirectory: dir }), /version/);
});

test("missing release notes fails generation hard", () => {
  const dir = makeAssetDirectory("1.2.3");
  assert.throws(() => createUpdateManifest({ ...baseInput, releaseNotes: "", assetDirectory: dir }), /releaseNotes/);
});

test("malformed repository fails generation hard", () => {
  const dir = makeAssetDirectory("1.2.3");
  assert.throws(() => createUpdateManifest({ ...baseInput, repository: "no-slash-here-at-all/", assetDirectory: dir }), /repository/);
});

test("validation detects removed mandatory fields (error injection)", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });

  const noVersion = { ...manifest, version: "" };
  assert.ok(validateUpdateManifest(noVersion).some((p) => p.includes("version")));

  const noNotes = { ...manifest, releaseNotes: "" };
  assert.ok(validateUpdateManifest(noNotes).some((p) => p.includes("releaseNotes")));

  const corruptHash = { ...manifest, assets: manifest.assets.map((a, i) => i === 0 ? { ...a, sha256: "xyz" } : a) };
  assert.ok(validateUpdateManifest(corruptHash).some((p) => p.includes("sha256")));

  const missingRuntime = { ...manifest, assets: manifest.assets.filter((a) => a.runtimeIdentifier !== "linux-x64") };
  assert.ok(validateUpdateManifest(missingRuntime).some((p) => p.includes("linux-x64")));

  const badUrl = { ...manifest, assets: manifest.assets.map((a, i) => i === 0 ? { ...a, assetUrl: "http://insecure.example/x.zip" } : a) };
  assert.ok(validateUpdateManifest(badUrl).some((p) => p.includes("assetUrl")));

  const zeroSize = { ...manifest, assets: manifest.assets.map((a, i) => i === 0 ? { ...a, sizeBytes: 0 } : a) };
  assert.ok(validateUpdateManifest(zeroSize).some((p) => p.includes("sizeBytes")));
});

test("sha256File is deterministic for identical content", () => {
  const dir = makeAssetDirectory("1.2.3");
  const first = sha256File(join(dir, releaseAssetName("1.2.3", "win-x64")));
  const second = sha256File(join(dir, releaseAssetName("1.2.3", "win-x64")));
  assert.equal(first, second);
});
