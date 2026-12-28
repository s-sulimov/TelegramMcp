# Code conventions

The project structure and the rules that must not be broken are described in [ARCHITECTURE.md](docs/ARCHITECTURE.md), and the server behavior in [SPEC.md](docs/SPEC.md). Read the first before changing the structure, and the relevant sections of the second before changing the behavior.

- Start method names with a verb, except for extension and test methods.
- Avoid nested ternary operators; use explicit control flow for multi-branch decisions.
- Avoid nested conditionals, loops, tries etc. Prefer guard clauses and flat control flow over nested conditionals.
- Use domain-specific names for variables, parameters, types, and methods; avoid vague placeholders when a clearer name exists.
- Do not keep a separate private field next to a property or getter method that manages the same value: callers inside the class could bypass its logic. Use the `field` keyword inside the property.
- Give types and members the lowest visibility that production code needs, and never raise it for tests. Test `private` members through the `internal` and `public` members that use them. The full rule is in section 4 of [ARCHITECTURE.md](docs/ARCHITECTURE.md).
- Name test methods `MethodUnderTest_Condition_ExpectedBehavior`, for example `SearchInFolderAsync_WhenMaxMatchesExceeded_StopsTelegramPaging`.
- Separate the sections of every test method with `// Arrange`, `// Act` and `// Assert` comments. Leave out `// Arrange` when there is nothing to arrange. Use a single `// Act & Assert` comment when the assertion runs the action itself, for example `Assert.ThrowsExactly`.
- Keep scripts and prompts out of the pipeline files in `.github/workflows`: put scripts in `scripts` and prompts in `.agents/prompts`. A step only runs a single command or passes parameters and the path of the prompt.
- To review code locally, follow [the local review skill](.agents/skills/local-review/SKILL.md). Review the whole project only when the user asks for it. Review the changes of the current branch when the user asks for it, and before you create a pull request.
