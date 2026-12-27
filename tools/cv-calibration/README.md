# CV grade calibration (round 3, CV7)

Checks whether Role Radar's CV grades agree with UK tech recruiters' grades.

1. Pick 30–50 sample CVs, with their owners' permission or made up.
2. Grade each one on /cv, and note the overall grade and the four part grades.
3. Ask 3–5 recruiters or hiring managers to grade the same CVs blind (A to E, same four parts). Don't show them the tool's grades.
4. Put every grade in one CSV: `cv,part,grader,grade`. Use `tool` as the grader for Role Radar's grades. `part` is `overall`, `readable`, `market`, `evidence` or `uk`. See `example-grades.csv` (made-up grades, there only to show the format).
5. Run `node tools/cv-calibration/kappa.mjs grades.csv`.

It prints Cohen's kappa (plain, and with quadratic weights) between the tool and each recruiter, and between the recruiters themselves. The recruiters' agreement with each other is the realistic ceiling. A rule whose part agrees much less than that should change. Keep only grades and ids in the CSV, never CV text.

`node tools/cv-calibration/kappa.mjs --self-test` checks the maths, including a worked example: 50 pairs with 70% observed agreement and 50% expected agreement give a kappa of 0.4.
