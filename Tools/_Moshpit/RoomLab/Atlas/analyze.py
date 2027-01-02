"""Fit reference families, score held-out seeds and compute a display-only UMAP."""

from pathlib import Path
import sys

import numpy as np
from scipy.spatial.distance import cdist
from sklearn.cluster import KMeans
from sklearn.preprocessing import StandardScaler


def transform(data, fields, reference):
    scaled = data.copy()
    for i in range(len(fields)):
        if data[reference, i].max() > 2:
            scaled[:, i] = np.log1p(data[:, i])
    scaled = StandardScaler().fit(scaled[reference]).transform(scaled)
    # Balance the four groups despite different numbers of correlated columns.
    for group in np.unique(fields[:, 0]):
        mask = fields[:, 0] == group
        scaled[:, mask] /= np.sqrt(mask.sum())
    return scaled


def compare(data, fields, rows, report=True):
    # Keep both versions of every seed in the same fold. The exact playtest
    # probes and all seed 42 neighborhoods are always outside the reference.
    seed = rows[:, 1].astype(int)
    old = rows[:, 0] == "old"
    grid = (seed != 42) & np.isin(rows[:, 0], ["old", "new"])
    n = len(data)
    distances = np.zeros((n, 2))
    votes = np.zeros(n, dtype=int)
    examples = np.zeros((n, 2, 5), dtype=int)
    for fold in range(5):
        train = grid & (seed % 5 != fold)
        query = np.flatnonzero(seed % 5 == fold)
        z = transform(data, fields, train & old)
        by_source = []
        for version in (0, 1):
            # Nearest match per independent world. One large region that
            # covers several samples only gets one vote in the neighborhood.
            mask = train & (old == (version == 0))
            ids = np.stack([np.flatnonzero(mask & (seed == s)) for s in np.unique(seed[mask])])
            pair = cdist(z[query], z[ids.ravel()]).reshape(len(query), *ids.shape)
            by_seed = pair.min(axis=2)
            top = by_seed.argsort(axis=1)[:, :5]
            best = np.take_along_axis(pair.argmin(axis=2), top, axis=1)
            examples[query, version] = ids[top, best]
            distances[query, version] = np.take_along_axis(by_seed, top, axis=1).mean(axis=1)
            by_source.append(by_seed)
        closest = np.minimum(*by_source).argsort(axis=1)[:, :12]
        votes[query] = np.take_along_axis(by_source[1] < by_source[0], closest, axis=1).sum(axis=1)

    baseline = np.sort(distances[grid & old, 0])
    percentile = np.searchsorted(baseline, distances[:, 0], side="right") * 100 / len(baseline)
    # Unusual for the old generator AND surrounded by examples from other
    # experimental seeds. Neither condition alone implies a new family.
    unusual = percentile >= 95
    candidate = unusual & (votes >= 10)
    if report:
        print("95th distance", np.quantile(baseline, 0.95))
        for label, mask in [("old", grid & old), ("new", grid & ~old)]:
            print(
                label,
                mask.sum(),
                "unusual",
                unusual[mask].sum(),
                "candidate",
                candidate[mask].sum(),
                "worlds",
                len(np.unique(seed[mask & candidate])),
                "votes",
                np.bincount(votes[mask]),
            )
    seeds = np.unique(seed[grid])
    rates = np.array(
        [[candidate[(seed == s) & (old == category)].mean() for category in (True, False)] for s in seeds]
    )
    boot = np.random.default_rng(180).choice(rates[:, 1] - rates[:, 0], (10000, len(rates))).mean(axis=1)
    return dict(
        percentile=percentile,
        votes=votes,
        candidate=candidate,
        examples=examples,
        distance=distances,
        interval=np.quantile(boot, [0.025, 0.975]) * 100,
        grid=grid,
    )


def main(root):
    samples = np.load(root / "features.npz")
    data, fields, rows = (samples[k] for k in ("data", "fields", "rows"))
    stats = compare(data, fields, rows)
    grid = stats["grid"]
    old = rows[:, 0] == "old"
    reference = grid & old
    z = transform(data, fields, reference)
    model = KMeans(n_clusters=14, n_init=30, random_state=91).fit(z[reference])
    family = model.predict(z)
    centers = cdist(model.cluster_centers_, z)
    centers[:, ~reference] = np.inf
    medoids = centers.argmin(axis=1)
    print("paired difference interval", stats["interval"])
    for i in (
        np.flatnonzero(~grid)[-3:].tolist()
        + np.flatnonzero((rows[:, 2] == "10") & (rows[:, 3] == "-107")).tolist()
    ):
        print(i, rows[i], "family", family[i], "rank", stats["percentile"][i], "votes", stats["votes"][i])
    for f, m in enumerate(medoids):
        mask = (family == f) & grid
        print(
            f,
            "example",
            m,
            "old, new, flags",
            (mask & old).sum(),
            (mask & ~old).sum(),
            (mask & ~old & stats["candidate"]).sum(),
            "median",
            np.round(
                np.median(data[mask & old][:, [0, 1, 3, 5, 7, 8, 13, 14, 15, 16, 18, 39, 40, 41]], axis=0), 2
            ),
        )
    np.savez(root / "scores.npz", **stats, family=family, medoids=medoids, z=z)
    # Neither cluster assignment nor novelty scoring uses this projection.
    from umap import UMAP

    embedding = UMAP(n_neighbors=26, min_dist=0.12, random_state=91, n_jobs=1, metric="euclidean")
    coords = np.empty((len(rows), 2))
    coords[grid] = embedding.fit_transform(z[grid])
    coords[~grid] = embedding.transform(z[~grid])
    assert np.isfinite(coords).all()
    np.save(root / "umap.npy", coords)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
