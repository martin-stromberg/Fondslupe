module.exports = {
  verifyRelease: (_, context) => {
    const expectedVersion = process.env.RELEASE_VERSION;

    if (!expectedVersion) {
      if (context.options.dryRun) {
        return;
      }

      throw new Error("RELEASE_VERSION must be set before semantic-release publishes a release.");
    }

    if (context.nextRelease.version !== expectedVersion) {
      throw new Error(
        `semantic-release resolved ${context.nextRelease.version}, but the prepared packages are for ${expectedVersion}.`
      );
    }
  }
};
