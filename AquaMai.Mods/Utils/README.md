# Utils

Debugging or diagnostic purpose utilities goes here. They don't affect the game play at all, but may show UIs if needed.

## LocalNoteLog

`LocalNoteLog` is an opt-in prototype for retaining the native per-note result stream.
During gameplay it writes only primitive events to a preallocated in-memory buffer. It does not serialize or touch the disk from the judgement path. At `ResultProcess.OnStart` it writes one JSONL record per entered side to `<game root>/LocalNoteLog/YYYY-MM.jsonl`.

The event keeps the runtime note index, native `NoteScore.EScoreType`/`NoteJudge.ETiming` numeric values, and timing values when the note hook exposes them. `GameScoreList.SetResult` supplies the native result stream, including `Miss` and `TooLate`; no new judgement categories are invented. Original-chart alignment and derived statistics are intentionally left to offline analysis.
