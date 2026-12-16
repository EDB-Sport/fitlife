// Checks pages of the GitHub Pages site (#1363): axe-core, the rule set it ships, run in jsdom (no browser), and two
// rules of our own. one-main: the page has exactly one <main> (axe's landmark-one-main is always "incomplete" in jsdom,
// with or without a <main>, so it can't fail here). table-caption: every <table> has a <caption> naming it (no axe
// rule asks for one). jsdom does no layout, so axe's color-contrast rule can't run and is off; the shared
// tools/ci/pages.css keeps contrast AA.
// Usage: node check.mjs <page.html>...   Prints PASS or one FAIL line per finding; exit 1 on any finding.
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { JSDOM } from "jsdom";

const axeSource = readFileSync(createRequire(import.meta.url).resolve("axe-core/axe.min.js"), "utf8");
let failed = false;

for (const file of process.argv.slice(2)) {
  const dom = new JSDOM(readFileSync(file, "utf8"), { runScripts: "outside-only", pretendToBeVisual: true });
  const { window } = dom;
  window.eval(axeSource);
  const results = await window.axe.run(window.document, { rules: { "color-contrast": { enabled: false } } });
  const findings = results.violations.map((v) => `${v.id} (${v.impact}): ${v.help}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
  const mains = window.document.querySelectorAll("main").length;
  if (mains !== 1) findings.push(`one-main (moderate): the page has exactly one <main>: found ${mains}`);
  window.document.querySelectorAll("table").forEach((table, index) => {
    if (!table.querySelector(":scope > caption")?.textContent.trim()) {
      findings.push(`table-caption (serious): every table has a caption that names it: table ${index + 1}`);
    }
  });
  for (const finding of findings) console.log(`FAIL  ${file}: ${finding}`);
  if (findings.length === 0) console.log(`PASS  ${file}: no axe violation, every table has a caption`);
  failed ||= findings.length > 0;
  window.close();
}
process.exit(failed ? 1 : 0);
