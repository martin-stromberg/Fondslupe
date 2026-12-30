import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import Ajv2020 from "ajv/dist/2020.js";
import addFormats from "ajv-formats";

const DEFAULT_SCHEMA_PATH = "scripts/update-manifest.schema.json";

export function createSchemaValidator(schemaPath = DEFAULT_SCHEMA_PATH) {
  const schema = JSON.parse(readFileSync(schemaPath, "utf8"));
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  addFormats(ajv);
  if (!ajv.validateSchema(schema)) {
    const details = ajv.errorsText(ajv.errors, { separator: "; " });
    throw new Error(`Update manifest schema is invalid: ${details}`);
  }
  return ajv.compile(schema);
}

export function validateUpdateManifestSchema(manifest, schemaPath = DEFAULT_SCHEMA_PATH) {
  const validate = createSchemaValidator(schemaPath);
  if (validate(manifest)) {
    return [];
  }
  return (validate.errors ?? []).map((error) =>
    `${error.instancePath || "/"} ${error.message ?? "schema violation"}`
  );
}

export function main(argv = process.argv) {
  const manifestPath = argv[2] ?? "update.json";
  const schemaPath = argv[3] ?? DEFAULT_SCHEMA_PATH;
  const manifest = JSON.parse(readFileSync(resolve(manifestPath), "utf8"));
  const problems = validateUpdateManifestSchema(manifest, schemaPath);
  if (problems.length > 0) {
    console.error(`Update manifest schema violations in ${manifestPath}:`);
    for (const problem of problems) {
      console.error(`- ${problem}`);
    }
    process.exitCode = 1;
    return;
  }
  console.log(`Update manifest schema valid: ${manifestPath}`);
}

const isMainModule = process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1]);
if (isMainModule) {
  main();
}
