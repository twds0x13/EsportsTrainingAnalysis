import { appendFile } from "node:fs/promises";
import semanticRelease from "semantic-release";

const result = await semanticRelease({ dryRun: true });
const version = result?.nextRelease?.version ?? "";
const shouldRelease = version.length > 0;

if (process.env.GITHUB_OUTPUT) {
  await appendFile(
    process.env.GITHUB_OUTPUT,
    `should_release=${shouldRelease}\nversion=${version}\n`,
    "utf8",
  );
} else if (shouldRelease) {
  console.log(`Next release version: ${version}`);
} else {
  console.log("No release will be published for this commit.");
}
