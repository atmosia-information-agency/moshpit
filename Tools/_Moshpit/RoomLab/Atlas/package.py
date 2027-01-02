"""Package the offline atlas. All annotations happen after the analysis."""

import argparse
import base64
import json
from pathlib import Path
import zlib

import numpy as np
from sklearn.cluster import KMeans
from sklearn.metrics import silhouette_score

import hallways


# Interpretations of the reference examples in the 60-seed survey. Key by the
# actual representative so that a refit cannot silently relabel cluster IDs.
NAMES = {
    (27, 112, 0): "Corridor maze",
    (33, 0, -56): "Open departments",
    (49, 0, -56): "Connected passages",
    (17, -56, -112): "Department hive",
    (46, 56, 56): "Narrow hall networks",
    (56, -56, 0): "Large room clusters",
    (10, -112, 112): "Corridor highways",
    (37, 0, -112): "Deep dead ends",
    (17, 112, -56): "Mixed room networks",
    (49, 56, 56): "Long departments",
    (29, -112, -56): "Parallel halls",
    (30, -112, -56): "Giga departments",
    (50, -112, -112): "Unbroken corridor fields",
    (25, 112, 56): "Broad thoroughfares",
}


def main(root, output, previous):
    meta = json.loads((root / "index.json").read_text())
    s = np.load(root / "scores.npz")
    a = np.load(root / "features.npz")
    coords = np.load(root / "umap.npy")
    rows, data, fields = a["rows"], a["data"], a["fields"]
    medoids, family, grid = s["medoids"], s["family"], s["grid"]
    old = rows[:, 0] == "old"
    flags = grid & s["candidate"]
    names = [NAMES.get(tuple(map(int, rows[i, 1:])), f"Family {f + 1}") for f, i in enumerate(medoids)]
    metrics = [
        list(fields[:, 1]).index(label)
        for label in (
            "Reach at 48",
            "Nearby but beyond 48",
            "Passage share",
            "Dominant theme share",
            "Reach at 16",
            "Tied first steps",
            "Detour share",
            "Department areas",
            "Largest department share",
            "Median long axis",
            "Median short axis",
            "Wall fraction",
        )
    ]
    summaries = []
    # Exploratory split of flagged experiments. Select k by silhouette in the
    # same full-dimensional space. Order the groups by median BFS coverage.
    flagged = np.flatnonzero(flags & ~old)
    groups = np.full(len(rows), -1)
    if len(flagged) >= 12:
        x = s["z"][flagged]
        fits = [KMeans(n_clusters=k, n_init=32, random_state=1).fit(x) for k in range(2, 7)]
        fit = max(fits, key=lambda model: silhouette_score(x, model.labels_))
        for k, center in enumerate(fit.cluster_centers_):
            ids = flagged[fit.labels_ == k]
            medoid = ids[np.linalg.norm(s["z"][ids] - center, axis=1).argmin()]
            medians = np.median(data[ids][:, metrics], axis=0)
            summaries.append(
                dict(
                    id=int(medoid),
                    count=len(ids),
                    seeds=len(np.unique(rows[ids, 1])),
                    reach=round(medians[0]),
                    beyond=round(100 * medians[1], 1),
                    key=k,
                )
            )
        summaries.sort(key=lambda g: -g["reach"])
        for j, g in enumerate(summaries):
            groups[flagged[fit.labels_ == g.pop("key")]] = j
            point = tuple(map(int, rows[g["id"], 1:]))
            g["name"] = {(9, -112, 0): "Open courts and rooms", (6, 0, 112): "Divided corridors"}.get(
                point, f"Candidate {j+1}"
            )

    records = []
    images = {}
    for i, (mode, seed, x, y) in enumerate(rows):
        key = f"{mode}-{seed}"
        if key not in images:
            images[key] = (root / f"{key}.bin").read_bytes()
            # Keep the walk overlay separate from the model's color raster.
            floors = np.fromfile(root / f"{key}.floor", np.uint8)
            images["hall-" + key] = np.packbits(floors == hallways.HALL, bitorder="little").tobytes()
        records.append(
            dict(
                mode=mode,
                seed=int(seed),
                x=int(x),
                y=int(y),
                pos=coords[i].round(5).tolist(),
                f=int(family[i]),
                rank=round(s["percentile"][i], 2),
                votes=int(s["votes"][i]),
                examples=s["examples"][i].tolist(),
                metrics=data[i, metrics].round(5).tolist(),
                group=int(groups[i]),
                survey=bool(grid[i]),
                flag=bool(flags[i]),
            )
        )
    if previous:
        for mode in ("new", "edge"):
            images["prior-" + mode] = (previous / f"{mode}-42.bin").read_bytes()
    payload = dict(
        access={mode: hallways.summary(root, meta["seeds"], mode)[4:].round(5).tolist() for mode in ("old", "new")},
        names=names,
        medoids=medoids.tolist(),
        records=records,
        summaries=summaries,
        interval=s["interval"].round(2).tolist(),
        meta=meta,
        worlds=len(np.unique(rows[flagged, 1])),
    )
    # One compressed stream, including the full rasters for exploring routes.
    header = json.dumps([payload, {k: len(v) for k, v in images.items()}], separators=(",", ":")).encode()
    blob = header + b"\n" + b"".join(images.values())
    encoded = base64.b64encode(zlib.compress(blob, 5)).decode()
    page = Path(__file__).with_name("atlas.html").read_text().replace("__PAYLOAD__", encoded)
    output.write_text(page)
    print(output, len(page), "bytes", summaries)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--previous", type=Path, help="Optional survey before hallway tuning")
    args = parser.parse_args()
    main(args.root, args.output, args.previous)
