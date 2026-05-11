# Agent Guidelines for ForMankind

This document provides essential information for AI coding agents working on ForMankind Game.

# Team workflow rules

All agents participate in one workflow.

Shared handoff file:
- Read `WORKFLOW_STATE.md` before starting work
- Update `WORKFLOW_STATE.md` before finishing work
- Never overwrite another section unnecessarily
- Preserve decisions, assumptions, blockers, and next steps

Workflow order:
1. Planner clarifies the request with the user
2. Planner writes clarified scope and acceptance criteria
3. Debater critiques the plan
4. Planner presents the finalized plan to the user for approval or notes
5. Implementor makes the change only after explicit user approval is recorded
6. Reviewer reviews the result

Approval rule:
- Implementation must not start until the user explicitly approves the current finalized plan
- If the user gives notes or changes instead of approval, the planner updates the plan and asks again
- Debater approval, planner approval, or silence from the user is not enough to proceed

Writing rules:
- Keep entries short and structured
- Prefer bullets over long paragraphs
- Record file paths when discussing code changes
- Record exact test commands and results
- Record unresolved questions under "Open Questions"

# Shared workflow rules

All agents must use WORKFLOW_STATE.md as the shared handoff file.

Before starting:
- Read WORKFLOW_STATE.md

After finishing:
- Update only the sections relevant to your role
- Preserve existing content unless it is outdated or clearly incorrect
- Add a short handoff note for the next agent

When working on code, dependencies, libraries, frameworks, or APIs:
- Record important findings in WORKFLOW_STATE.md

Do not use chat history as the only source of truth.
WORKFLOW_STATE.md is the canonical workflow record.
