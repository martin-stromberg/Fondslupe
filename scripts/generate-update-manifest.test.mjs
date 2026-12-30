import { mkdtempSync, writeFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test, after } from "node:test";
import assert from "node:assert/strict";
import {
  createUpdateManifest,
  validateUpdateManifest,
  releaseAssetName,
  sha256File
} from "./generate-update-manifest.mjs";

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
  publishedAt: "2026-01-01T00:00:00.000Z",
  repository: "martin-stromberg/Fondslupe",
  tag: "v1.2.3",
  channel: "prerelease",
  prerelease: true
};

test("valid manifest passes validation with all mandatory fields", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });

  assert.equal(manifest.schemaVersion, "1");
  assert.equal(manifest.productName, "Fondslupe");
  assert.equal(manifest.version, "1.2.3");
  assert.equal(manifest.channel, "prerelease");
  assert.equal(manifest.prerelease, true);
  assert.equal(manifest.assets.length, 2);
  for (const asset of manifest.assets) {
    assert.match(asset.assetName, /^Fondslupe-v1\.2\.3-(win|linux)-x64\.zip$/);
    assert.match(asset.assetUrl, /^https:\/\/github\.com\/martin-stromberg\/Fondslupe\/releases\/download\/v1\.2\.3\//);
    assert.match(asset.sha256, /^[0-9a-f]{64}$/);
    assert.ok(asset.sizeBytes > 0);
  }

  assert.deepEqual(validateUpdateManifest(manifest), []);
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

test("malformed repository fails generation hard", () => {
  const dir = makeAssetDirectory("1.2.3");
  assert.throws(() => createUpdateManifest({ ...baseInput, repository: "no-slash-here-at-all/", assetDirectory: dir }), /repository/);
});

test("validation detects removed mandatory fields (error injection)", () => {
  const dir = makeAssetDirectory("1.2.3");
  const manifest = createUpdateManifest({ ...baseInput, assetDirectory: dir });

  const noSchema = { ...manifest, schemaVersion: "" };
  assert.ok(validateUpdateManifest(noSchema).some((p) => p.includes("schemaVersion")));

  const noChannel = { ...manifest, channel: "" };
  assert.ok(validateUpdateManifest(noChannel).some((p) => p.includes("channel")));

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
