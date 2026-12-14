import {readFileSync, readdirSync} from "node:fs";
import assert from "node:assert/strict";

const read = path => readFileSync(new URL("../" + path, import.meta.url), "utf8");
const palette = new Map();
for (const [, key, dark, light] of read("Services/ThemeService.cs").matchAll(/\("(\w+)",\s*"(#[\da-f]{6})",\s*"(#[\da-f]{6})"\)/gi))
  palette.set(key, [dark, light]);

function luminance(hex) {
  const rgb = hex.slice(1).match(/../g).map(pair => parseInt(pair, 16) / 255)
    .map(v => v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
  return 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2];
}

for (const [ink, surface] of [
  ["TextSecondary", "IconBoxBg"], ["TextSecondary", "CardBg"], ["ActionText", "ActionBg"],
  ["BadColor", "BadSoftBg"], ["BadColor", "CardBg"], ["WarnColor", "WarnSoftBg"],
]) {
  const ratios = [0, 1].map(i => {
    const a = luminance(palette.get(ink)[i]), b = luminance(palette.get(surface)[i]);
    return (Math.max(a, b) + .05) / (Math.min(a, b) + .05);
  });
  console.log(ink, surface, ...ratios.map(x => x.toFixed(2)));
  assert.ok(ratios.every(x => x >= 4.5), ink + " on " + surface);
}

for (const name of ["Main", "Templates", "Check", "Profile", "Scan"]) {
  const page = read("Views/" + name + "Page.xaml");
  assert.equal(page.split('Style="{StaticResource SectionHeading}"').length, 2, name);
  assert.ok(page.includes("38,42,38,"), name);
}

const images = readdirSync(new URL("../Resources/Images/", import.meta.url))
  .filter(name => /^gostik_.*\.png$/.test(name));
assert.equal(images.length, 10);
for (const file of images) {
  const png = readFileSync(new URL("../Resources/Images/" + file, import.meta.url));
  assert.equal(png.readUInt32BE(16), png.readUInt32BE(20), file);
}
console.log("5 section headings, 10 square mascot assets");
