# AI test results

5 sample desktops (1920×1080, full quality). The models ran on CPU only, on a 4-core GitHub Windows runner with no graphics card. On a PC with a graphics card each check takes seconds.

## Run 1 (3 December 2026, first prompt)

| Model | Tasks found (of 7) | Made-up tasks | Empty desktop handled | Time per screenshot (CPU) |
|---|---|---|---|---|
| Qwen2.5-VL-3B (default) | 4 | 0 | yes | ~6 min |
| Gemma 3 4B | 3 | 1 | no | ~3.3 min |
| SmolVLM2 2.2B | 2 | 3 | no | ~3.5 min |

Misses that all the models shared:
- The Blender render shown only as "Sample 512/1024 · Remaining 00:12:30".
- The Node.js installer bar, which has no number. They called it 100%; it is about 80%.

Changes after run 1:
- The prompt now explains frame and sample counts, "Remaining" and ETA, and bars with no number.
- Replies with no part-done percent and no time left are dropped as guesses.

## Run 2 (3 December 2026, new prompt and guess filter)

| Model | Tasks found (of 7) | Made-up tasks | Empty desktop handled | Time per screenshot (CPU) |
|---|---|---|---|---|
| Qwen2.5-VL-3B (default) | 4 | 1 | yes | ~6.8 min |
| Gemma 3 4B | 2 | 4 | yes (was no) | ~1.7 min |
| SmolVLM2 2.2B | 2 | 1 | yes (was no) | ~2.7 min |

- With the guess filter, all three models now leave the empty desktop empty.
- Qwen is still the most accurate, so it stays the recommended model.
- The Node.js bar with no number is still read as 100% by every model. That is a limit of these small models.
- Gemma now sees the Blender render but reads the percent wrong.

Change after run 2:
- A "time left" with no time in it ("Remaining", "35%", "Copying new files") is now dropped, and the task is kept.
