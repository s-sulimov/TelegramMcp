# Comment format

The review has two parts: inline comments and a summary.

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

Severities:

- **Critical**: breaks the build, loses data, or opens a vulnerability.
- **Major**: a bug or a design flaw that should be fixed before merge.
- **Minor**: a real issue that can wait.
- **Nit**: a small improvement.

## Summary

- The verdict.
- The number of issues by severity.
- The issues that have no inline comment.

If you found no issues, say so.
