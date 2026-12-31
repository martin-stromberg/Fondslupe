import { test } from "node:test";
import assert from "node:assert/strict";
import { createRequire } from "node:module";

// Guards the two pre-release chains (staging: X.Y.Z-rc.N, projekt/fondslupe:
// X.Y.Z-rc-projekt.N) against regressions in the versioning design. The ordering
// invariants are evaluated with a mirror of the msTools.Updater SemanticVersion
// comparison (version 0.11.0-rc.8, decompiled contract): prerelease identifiers are
// dot-separated, numeric identifiers compare numerically and sort before alphanumeric
// identifiers, alphanumeric identifiers compare ordinal case-insensitively, and a
// release without prerelease sorts after any prerelease of the same base version.

const require = createRequire(import.meta.url);
const releaseConfig = require("../release.config.js");

function parseVersion(value) {
  const match = /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$/.exec(value);
  assert.ok(match, `test version '${value}' must be valid semver`);
  return {
    major: Number(match[1]),
    minor: Number(match[2]),
    patch: Number(match[3]),
    prerelease: match[4] ?? null
  };
}

function comparePrereleaseIdentifiers(left, right) {
  if (left === null && right === null) {
    return 0;
  }
  if (left === null) {
    return 1;
  }
  if (right === null) {
    return -1;
  }

  const leftParts = left.split(".");
  const rightParts = right.split(".");
  const length = Math.max(leftParts.length, rightParts.length);
  for (let index = 0; index < length; index += 1) {
    if (index >= leftParts.length) {
      return -1;
    }
    if (index >= rightParts.length) {
      return 1;
    }

    const leftNumeric = /^\d+$/.test(leftParts[index]);
    const rightNumeric = /^\d+$/.test(rightParts[index]);
    if (leftNumeric && rightNumeric) {
      const diff = Number(leftParts[index]) - Number(rightParts[index]);
      if (diff !== 0) {
        return Math.sign(diff);
      }
      continue;
    }
    if (leftNumeric !== rightNumeric) {
      return leftNumeric ? -1 : 1;
    }

    const leftLower = leftParts[index].toLowerCase();
    const rightLower = rightParts[index].toLowerCase();
    if (leftLower !== rightLower) {
      return leftLower < rightLower ? -1 : 1;
    }
  }

  return 0;
}

// Mirror of msTools.Updater SemanticVersion.CompareTo.
export function compareVersionsMsTools(leftValue, rightValue) {
  const left = parseVersion(leftValue);
  const right = parseVersion(rightValue);
  for (const field of ["major", "minor", "patch"]) {
    if (left[field] !== right[field]) {
      return Math.sign(left[field] - right[field]);
    }
  }

  return comparePrereleaseIdentifiers(left.prerelease, right.prerelease);
}

function projectBranch() {
  return releaseConfig.branches.find(
    (branch) => typeof branch === "object" && branch.name === "projekt/fondslupe"
  );
}

test("release config defines the project branch as prerelease chain rc-projekt", () => {
  const branch = projectBranch();
  assert.ok(branch, "release.config.js must contain a branch entry for projekt/fondslupe");
  assert.equal(branch.prerelease, "rc-projekt");
  assert.equal(branch.channel, "projekt");
});

test("the staging chain keeps its own unchanged prerelease identifier rc", () => {
  const staging = releaseConfig.branches.find(
    (branch) => typeof branch === "object" && branch.name === "staging"
  );
  assert.ok(staging, "release.config.js must keep the staging branch entry");
  assert.equal(staging.prerelease, "rc");
});

test("rc-projekt is a single semver prerelease identifier (semantic-release tag matching)", () => {
  // semantic-release matches a branch's own tags by exact array-element equality on the
  // dot-split prerelease identifiers. A dotted value like 'rc.projekt' would never match
  // and the chain counter could never increment - the identifier must not contain a dot.
  assert.equal(projectBranch().prerelease.includes("."), false, "prerelease identifier must be a single identifier without dots");
});

test("project chain versions are valid semver-shaped release versions", () => {
  assert.doesNotThrow(() => parseVersion("1.0.0-rc-projekt.1"));
});

test("project chain is newer than every same-base staging rc version (msTools ordering)", () => {
  // Installed instances start on the staging chain (e.g. 1.0.0-rc.1) and must accept the
  // project chain as an update, no matter how high the staging rc counter already is.
  assert.ok(compareVersionsMsTools("1.0.0-rc-projekt.1", "1.0.0-rc.1") > 0);
  assert.ok(compareVersionsMsTools("1.0.0-rc-projekt.1", "1.0.0-rc.99") > 0);
});

test("staging rc versions are never newer than same-base project versions (no cross-chain downgrade)", () => {
  // When a staging pre-release is published after a project release, instances on the
  // project chain must reject it - otherwise they would silently switch chains.
  assert.ok(compareVersionsMsTools("1.0.0-rc.2", "1.0.0-rc-projekt.1") < 0);
  assert.ok(compareVersionsMsTools("1.0.0-rc.99", "1.0.0-rc-projekt.1") < 0);
});

test("project chain is monotonically increasing within itself", () => {
  assert.ok(compareVersionsMsTools("1.0.0-rc-projekt.2", "1.0.0-rc-projekt.1") > 0);
  assert.ok(compareVersionsMsTools("1.0.0-rc-projekt.10", "1.0.0-rc-projekt.9") > 0);
  // A base-version bump (feat commit) keeps monotonicity across the reset counter.
  assert.ok(compareVersionsMsTools("1.1.0-rc-projekt.1", "1.0.0-rc-projekt.9") > 0);
});

test("the eventual stable release is newer than every prerelease of its base version", () => {
  assert.ok(compareVersionsMsTools("1.0.0", "1.0.0-rc-projekt.99") > 0);
  assert.ok(compareVersionsMsTools("1.0.0", "1.0.0-rc.99") > 0);
});
