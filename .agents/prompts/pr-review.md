# Pull request review in the pipeline

The caller gives you the repository, the pull request number and the name of one skill. The head commit of the
pull request is checked out in the working directory.

Review this pull request by following the skill in `.agents/skills/pr-review/SKILL.md`, together with the files it
refers to. Carry out only the named skill: the others run separately.

On pull request events the GitHub action replaces AGENTS.md, CLAUDE.md and `.claude/` with the base branch's
versions, and keeps the pull request's versions under `.claude-pr/`. If `.claude-pr/` exists, read the project
conventions from there: the pull request's versions are the ones that apply.

Return the review as structured output. A later step publishes it on the pull request.
