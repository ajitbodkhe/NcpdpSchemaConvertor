- source_plan: `_bmad-output/epic-newrx-converter/tickets/story-edit-a-shared-mapping-rule-plan.md`
  summary: Add HTTP-level tests for the /api/mappings functions (status mapping, 422 body shape, catch-all id decoding such as `..%2Fenvelope`).
  evidence: Story 4's Verification marks these rows "API test", but the test project references only the library, so MappingFunctions is covered by store-level tests and a manual curl run only.
