# Compare runs

The page **Local AI** answers one question: which measured GPU target kept the speed you need with the least chip power? It reads figures that you measured yourself, or one published example. It changes no setting, starts no model, keeps no copy of your file and sends nothing.

## Use it

1. Choose **Copy a blank results file**, save it as `.json`, and replace the zeros with your means.
2. Choose **Open my results…** and confirm that all rows belong together: same computer, system version, power source, model, quantization, context length, runtime and task.
3. Set how much of the generation speed you need, and whether long prompts count too.

Among the rows that meet the goal, the page picks the one with the lowest chip power. On equal power it prefers limits off, then the least restrictive target. It compares the figures exactly as they are in the file and never guesses a value between two rows. If the file has spreads and another target met the goal with a difference in chip power inside them, the page names it below the result: which of the two uses less is uncertain.

To try a target, you set it yourself. The control on the page **Performance** takes watts, so work out the percentage first: 70% on a card with a default limit of 350 W is 245 W. The watts in your file are what the card used, not a limit to set.

Keys: Ctrl+O opens a file, Ctrl+Shift+C copies the comparison, Ctrl+R resets the goal, Ctrl+Shift+Delete clears everything. The copied text holds the goal, the figures and nothing about you, your model or your files.

**Explore one M4 Max example** shows the published measurement of one Mac. It is history. A Mac’s target is a percentage of something else than a PC’s, so nothing in it can be applied here.

## The file

```json
{
  "schema": "perflimiter.comparison.v1",
  "source": "local-summary",
  "scope": "chip-during-generation",
  "targetKind": "windows-gpu-default-power-percent",
  "cohort": "my-comparison-1",
  "rows": [
    {"gpuTargetPct": null, "runs": 0, "decodeTps": 0, "promptTps": 0, "chipW": 0},
    {"gpuTargetPct": 50,   "runs": 0, "decodeTps": 0, "promptTps": 0, "chipW": 0}
  ]
}
```

| Field | Meaning |
| --- | --- |
| `cohort` | Your own label, 1 to 64 letters, digits, dots, hyphens or underscores. Only this page shows it |
| `gpuTargetPct` | The power limit of the graphics card in whole percent of its default power limit. `null` is limits off; exactly one row has it |
| `runs` | How many runs the means are made of |
| `decodeTps` | Tokens per second while the model writes |
| `promptTps` | Tokens per second while it reads a long prompt |
| `chipW` | Mean power in watts while the model writes, as the driver reports it for the graphics card that ran the model. Not the whole PC, the processor or the battery |
| `decodeTpsSpread`, `promptTpsSpread`, `chipWSpread` | Optional: the largest run minus the smallest. With them the page can say which differences are uncertain |

The file is refused, with the reason, if it is larger than 1 MiB, has more than 102 rows, names a field or a target twice, has a field this format doesn’t know, or has a figure that isn’t a plain number above zero. The last good comparison stays open.

Files from a Mac have the `targetKind` `mac-gpu-calibrated-percent`. They can be opened, and every target then says “Mac GPU”.

## Measure well

Warm up first, take turns between limits off and the limit, keep the model and the input the same, and close other work. Take the token counts from the program that runs the model, not from the number of pieces it streams. Two runs are good for exploring. The page tells you so until every row has at least five.

Chip power during generation says nothing about battery time, the whole computer, or how long a job takes from start to end.

## For developers

The rules are in [`src/RunComparison.cs`](../src/RunComparison.cs) and the page in [`src/Ui/CompareRuns.cs`](../src/Ui/CompareRuns.cs). The cases in [`shared/comparison/v1`](../shared/comparison/v1) are the ones the Mac app has to pass too. [`SOURCE.txt`](../shared/comparison/SOURCE.txt) says where they come from.
