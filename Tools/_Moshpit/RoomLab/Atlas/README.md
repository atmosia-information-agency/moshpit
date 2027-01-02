# Long March biome atlas

This standalone survey runs the packaged Room Lab in headless Chromium. It does not change the game
or the generator. See the [survey results](../../../../docs/gamemodes/long-march-generation.md#architectural-biome-survey).

## Rebuild

Use Node with Playwright, Chromium at `/usr/bin/chromium` or `$CHROMIUM`, and Python with NumPy,
SciPy, Numba, scikit-learn and umap-learn. The reference run used Python 3.14, NumPy 2.4.6,
SciPy 1.17.1, Numba 0.68.1, scikit-learn 1.10.0 and umap-learn 0.6.1. From this directory run

```sh
work=$(mktemp -d)
node sample.cjs "$HOME/Documents/Moshpit-Room-Lab.html" "$work"
python3 hallways.py "$work"
python3 measure.py "$work"
python3 analyze.py "$work"
python3 package.py "$work" "$HOME/Documents/Moshpit-Biome-Atlas.html"
```

Open the output directly in a modern browser. It embeds the samples, measurements and UMAP. Keep
`$work` to inspect the intermediate arrays or remove it after packaging. For the optional **Before
tuning** comparison, pass `--previous` to `package.py` with the earlier survey directory containing
`new-42.bin` and `edge-42.bin`. This option only adds two switchable rasters.

## What the survey measures

* `sample.cjs` runs seeds 1–60 with experiments off and on. It also reproduces the earlier diffusion
  controls and exports a diagnostic crop at (−107, −303). A byte represents a wall, passage or
  visible department color. Openings count as passage floor. The model never reads style, room ID,
  coordinates, seed or generator settings as predictors.
* `hallways.py` uses a separate `.floor` raster with wall, opening, hallway and room classes.
  It reports floor shares and the first distance at which 10%, 20% or 30% of cumulatively reachable
  floor is hallway, starting at up to 512 random room tiles per seed. The summary and a packed
  hallway mask support the interactive walk. See the [tuning comparison](../../../../docs/gamemodes/long-march-generation.md#room-lab-hallway-tuning).
* `measure.py` takes a 5 by 5 grid of centers 56 tiles apart. Each center gets 57 and 113 tile square
  views. Straight runs are measured on the surrounding raster and stop at its edge. Contiguous
  department colors, wall groups, open interiors and sightlines describe local shape. Nine cardinal
  breadth-first searches measure travel with doors open and furniture omitted. The 417 tile survey
  leaves space for every 48-step walk, including the offset to the nearest starting floor.
* `analyze.py` groups measurements into surface, sightlines, composition and travel. It log-transforms
  count and length features, standardizes each column and divides by the square root of the group
  size. Seed 42 and all extra probes stay out of fitting. Fourteen K-means centers describe the
  baseline at one chosen resolution. UMAP places both versions on a shared visual map. Neither the
  projection nor the family labels feed the novelty test.
* Five folds hold out entire seed pairs. Each fold fits scaling on the remaining baseline seeds.
  Rarity ranks the mean distance to the five closest distinct baseline seeds against held-out
  baseline scores. Separately, each remaining seed votes for its closer version. A flag requires
  at least the 95th percentile and ten experimental votes among the twelve nearest seeds. Report
  baseline flags under the same rule. A paired seed bootstrap describes the rate difference for
  the fitted model. The cutoffs are exploratory and do not establish that a new biome exists.
* `package.py` splits experimental flags using K-means in the full measurement space and selects
  among two to six groups by silhouette. It adds human names keyed to representative examples.
  Revisit the names, curated examples and notes in `atlas.html` after changing inputs or methods.
