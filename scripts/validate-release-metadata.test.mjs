import { test } from "node:test";
import assert from "node:assert/strict";
import { validateReleaseMetadata, RELEASE_METADATA_REQUIRED_FIELDS } from "./validate-release-metadata.mjs";

const validMetadata = {
  schemaVersion: "1",
  productName: "Fondslupe",
  version: "1.2.3-rc.1",
  commitSha: "0123456789abcdef0123456789abcdef01234567",
  buildUtc: "2026-01-01T00:00:00.000Z",
  runtimeIdentifier: "win-x64",
  packageFormat: "zip",
  updateChannel: "prerelease"
};

test("complete metadata passes validation", () => {
  assert.deepEqual(validateReleaseMetadata(validMetadata), []);
});

test("every missing mandatory field is reported (error injection)", () => {
  for (const field of RELEASE_METADATA_REQUIRED_FIELDS) {
    const corrupt = { ...validMetadata, [field]: "" };
    const problems = validateReleaseMetadata(corrupt);
    assert.ok(
      problems.some((p) => p.includes(field)),
      `expected a validation problem for missing '${field}', got: ${problems.join("; ")}`);
  }
});

test("completely empty metadata reports all mandatory fields", () => {
  const problems = validateReleaseMetadata({});
  assert.equal(problems.length, RELEASE_METADATA_REQUIRED_FIELDS.length);
});

test("invalid buildUtc is reported", () => {
  const problems = validateReleaseMetadata({ ...validMetadata, buildUtc: "not-a-date" });
  assert.ok(problems.some((p) => p.includes("buildUtc")));
});

test("unexpected runtime identifier is reported", () => {
  const problems = validateReleaseMetadata({ ...validMetadata, runtimeIdentifier: "osx-arm64" });
  assert.ok(problems.some((p) => p.includes("runtimeIdentifier")));
});

test("linux runtime is accepted", () => {
  assert.deepEqual(validateReleaseMetadata({ ...validMetadata, runtimeIdentifier: "linux-x64" }), []);
});
