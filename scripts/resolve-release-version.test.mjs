import { test } from "node:test";
import assert from "node:assert/strict";
import {
  parseNextReleaseVersion,
  parseManualTag,
  expectedReleaseAssetNames,
  releaseHasExpectedAssets
} from "./resolve-release-version.mjs";

test("parses the next release version from semantic-release output", () => {
  assert.equal(parseNextReleaseVersion("noise\nThe next release version is 1.2.3\nmore"), "1.2.3");
  assert.equal(parseNextReleaseVersion("The next release version is 1.2.3-rc.1"), "1.2.3-rc.1");
  assert.equal(parseNextReleaseVersion("nothing here"), null);
});

test("strips ANSI color sequences before parsing", () => {
  const prefixColored = "[32mThe next release version is 1.2.3-rc.1";
  assert.equal(parseNextReleaseVersion(prefixColored), "1.2.3-rc.1");
  const aroundVersion = "The next release version is [32m1.2.3-rc.1" + " done";
  assert.equal(parseNextReleaseVersion(aroundVersion.replace("[39m", "")), "1.2.3-rc.1");
});

test("parses manual v-tags and rejects invalid ones", () => {
  assert.equal(parseManualTag("v1.2.3"), "1.2.3");
  assert.equal(parseManualTag("v1.2.3-rc.1"), "1.2.3-rc.1");
  assert.throws(() => parseManualTag("1.2.3"), /vX\.Y\.Z/);
  assert.throws(() => parseManualTag("v1.2"), /not a valid/);
});

test("expected asset names cover both runtimes and the manifest", () => {
  const names = expectedReleaseAssetNames("2.0.0");
  assert.deepEqual(names, [
    "Fondslupe-v2.0.0-win-x64.zip",
    "Fondslupe-v2.0.0-linux-x64.zip",
    "update-manifest.json"
  ]);
});

test("release asset completeness check", () => {
  const release = {
    assets: [
      { name: "Fondslupe-v2.0.0-win-x64.zip", state: "uploaded", size: 100 },
      { name: "Fondslupe-v2.0.0-linux-x64.zip", state: "uploaded", size: 100 },
      { name: "update-manifest.json", state: "uploaded", size: 10 }
    ]
  };
  assert.equal(releaseHasExpectedAssets(release, "2.0.0"), true);
  const incomplete = { assets: release.assets.slice(0, 2) };
  assert.equal(releaseHasExpectedAssets(incomplete, "2.0.0"), false);
  const zeroSize = { assets: release.assets.map((a, i) => i === 0 ? { ...a, size: 0 } : a) };
  assert.equal(releaseHasExpectedAssets(zeroSize, "2.0.0"), false);
});
