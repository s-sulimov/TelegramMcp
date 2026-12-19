# Code conventions

- Start method names with a verb, except for extension and test methods.
- Avoid nested ternary operators; use explicit control flow for multi-branch decisions.
- Avoid nested conditionals, loops, tries etc. Prefer guard clauses and flat control flow over nested conditionals.
- Use domain-specific names for variables, parameters, types, and methods; avoid vague placeholders when a clearer name exists.
- In application projects that are not packaged as NuGet libraries, expose types and members publicly only when another non-test project consumes them; internal test-only use must rely on InternalsVisibleTo.
- Name test methods `MethodUnderTest_Condition_ExpectedBehavior`, for example `SearchInFolderAsync_WhenMaxMatchesExceeded_StopsTelegramPaging`.
- Separate the sections of every test method with `// Arrange`, `// Act` and `// Assert` comments.
