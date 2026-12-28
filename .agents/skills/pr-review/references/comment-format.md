# Comment format

The review has three parts: inline comments, a summary and the coverage.

## Inline comments

One comment per issue, with these fields:

- `path`: the file, relative to the repository root.
- `line`: a line of the new file version that is inside the diff.
- `start_line`: the first line, only when the comment covers a range of lines.
- `body`: the comment text.

An issue on a line outside the diff gets no inline comment. Put it into the summary instead.

Start each comment with the severity and the category, for example `**Major – Security.**`.
Then explain the problem, why it matters and how to fix it. For a small, self-contained fix add a
GitHub ```` ```suggestion ```` block that replaces the commented lines.

Each area skill defines when to use a severity. Use its table, and these general meanings for everything else:

- **Critical**: must be fixed before merge, because it breaks the build or the main scenario, loses data,
  or gives an attacker a real path to do harm.
- **Major**: a bug or a design flaw that should be fixed before merge.
- **Minor**: a real issue that can wait.
- **Nit**: a small improvement.

## Summary

- The verdict.
- The number of issues by severity.
- The issues that have no inline comment.
- The questions that the area skills ask: what could not be confirmed, and why it matters. Leave this part
  out if there are none. A question is not an issue and does not count towards the numbers.

If you found no issues, say so.

## Coverage

One entry for each skill that you were asked to carry out, in the order of the checklist, with these fields:

- `skill`: the name of the skill.
- `checked`: what you actually checked: which files or parts of the code, and how.
- `not_checked`: what you did not check and why, or an empty string if nothing is left. If the skill does
  not apply to this pull request, say so here.

Keep each field to one or two sentences. An honest gap is more useful than a claim that everything is
checked. Do not repeat the coverage in the summary.
