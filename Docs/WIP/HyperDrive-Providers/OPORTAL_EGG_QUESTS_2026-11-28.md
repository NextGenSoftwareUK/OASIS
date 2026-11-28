# Durable egg quests and leaderboard — implementation in progress

Core17a22e33replaces process-only quest/leaderboard dictionaries with real owner-scoped Holon settings reads. Native writers persist JSON lists under Eggs/quests and Eggs/questLeaderboard, preserving the collection key. Current quests filter IsActive; leaderboard preserves stored ranks and sorts real scores descending. Missing keys are genuine empty lists; failed/malformed native data returns real errors. No invented quest/rank/score.

The existing constructor now publicly supports an explicitly supplied ProviderManager for real scoped native hosts. Existing REST routes/DTOs and source/deployed DNA unchanged; no new HTTP endpoints. One new remaining-tab journey/native persistence acceptance pending. Collection/hatch46176813187retained without replay. No shared backend/local output/owner action.
