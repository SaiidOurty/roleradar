// Round 4, PR 15: the CV page's file-reading messages (wwwroot/js/cv.js), as CI runs them: node tests/js/cv.test.mjs
import fs from "fs";
const src = fs.readFileSync(new URL("../../src/RoleRadar.Web/wwwroot/js/cv.js", import.meta.url), "utf8");
const { explain } = await import("data:text/javascript," + encodeURIComponent(src));
const check = (name, ok) => { console.log((ok ? "ok   " : "FAIL ") + name); if (!ok) process.exitCode = 1; };
const named = name => Object.assign(new Error("x"), { name });

check("a password gets the password message", explain(named("PasswordException"), true).includes("has a password"));
check("a damaged PDF says damaged", explain(named("InvalidPDFException"), true).includes("looks damaged"));
check("a PDF format error says damaged", explain(named("FormatError"), true).includes("looks damaged"));
check("an old browser (missing function) says browser", explain(new TypeError("data.toHex is not a function"), true).includes("Your browser couldn't run"));
check("an old browser (syntax it can't parse) says browser", explain(new SyntaxError("Unexpected token"), true).includes("Your browser couldn't run"));
check("nothing else mentions a password", !explain(new Error("other"), true).includes("password") && !explain(new Error("other"), false).includes("password"));
check("a Word file gets a Word message", explain(new Error("zip"), false).includes("Word file"));
