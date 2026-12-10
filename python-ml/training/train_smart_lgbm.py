import glob
import os
import joblib
import lightgbm as lgb
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd
from sklearn.metrics import (
    average_precision_score,
    precision_recall_curve,
    roc_auc_score,
    roc_curve,
)

DATA_DIR = os.path.join("data", "backblaze")
MODEL_PATH = os.path.join("app", "models", "disk_lgbm.joblib")
PLOT_PATH = os.path.join("notebooks", "disk_pr_curve.png")

SMART_COLS = [
    "smart_5_raw",    # Reallocated Sectors Count
    "smart_9_raw",    # Power-On Hours
    "smart_187_raw",  # Reported Uncorrectable Errors
    "smart_188_raw",  # Command Timeout
    "smart_194_raw",  # Drive Temperature (C)
    "smart_197_raw",  # Current Pending Sector Count
    "smart_198_raw",  # Offline Uncorrectable Sector Count
]
KEEP_COLS = {"date", "serial_number", "failure", *SMART_COLS}


def load_backblaze_sample(data_dir: str, healthy_sample_frac: float = 0.08) -> pd.DataFrame:
    files = sorted(glob.glob(os.path.join(data_dir, "*.csv")))
    if not files:
        raise FileNotFoundError(f"No CSV files found in {data_dir}")

    print(f"Scanning {len(files)} daily Backblaze CSVs...")
    chunks = []
    for path in files:
        df = pd.read_csv(path, usecols=lambda c: c in KEEP_COLS, low_memory=False)
        chunks.append(df)

    full = pd.concat(chunks, ignore_index=True)
    full["date"] = pd.to_datetime(full["date"])

    # Keep 100% of drives that ever failed + a deterministic sample of healthy drives
    failed_serials = set(full.loc[full["failure"] == 1, "serial_number"].unique())
    healthy_serials = full.loc[~full["serial_number"].isin(failed_serials), "serial_number"].unique()

    rng = np.random.default_rng(42)
    keep_healthy = set(
        rng.choice(
            healthy_serials,
            size=max(1, int(len(healthy_serials) * healthy_sample_frac)),
            replace=False,
        )
    )

    subset = full[full["serial_number"].isin(failed_serials | keep_healthy)].copy()
    print(
        f"Kept {len(failed_serials)} failing drives and {len(keep_healthy)} healthy drives "
        f"({len(subset):,} daily rows)."
    )
    return subset


def engineer_features(df: pd.DataFrame) -> tuple[pd.DataFrame, list[str]]:
    df = df.sort_values(["serial_number", "date"]).reset_index(drop=True)

    for col in SMART_COLS:
        if col not in df.columns:
            df[col] = 0.0
        df[col] = df[col].fillna(0.0).astype(np.float32)

    # Label = 1 if this drive fails within the next 14 days
    fail_dates = (
        df.loc[df["failure"] == 1]
        .groupby("serial_number")["date"]
        .min()
        .rename("fail_date")
    )
    df = df.merge(fail_dates, on="serial_number", how="left")
    days_to_fail = (df["fail_date"] - df["date"]).dt.days
    df["will_fail_14d"] = ((days_to_fail >= 0) & (days_to_fail <= 14)).astype(np.int8)

    # 7-day rolling deltas per drive (rate of degradation)
    delta_cols = []
    for col in ["smart_5_raw", "smart_187_raw", "smart_188_raw", "smart_197_raw", "smart_198_raw"]:
        delta_name = f"{col}_delta7"
        df[delta_name] = (
            df.groupby("serial_number")[col]
            .diff(periods=7)
            .fillna(0.0)
            .clip(lower=0.0)
            .astype(np.float32)
        )
        delta_cols.append(delta_name)

    feature_cols = SMART_COLS + delta_cols
    return df, feature_cols


def train():
    raw = load_backblaze_sample(DATA_DIR)
    df, feature_cols = engineer_features(raw)

    # Chronological split to prevent future leakage
    unique_dates = np.sort(df["date"].unique())
    split_date = unique_dates[int(len(unique_dates) * 0.75)]

    train_df = df[df["date"] < split_date]
    test_df = df[df["date"] >= split_date]

    X_train, y_train = train_df[feature_cols], train_df["will_fail_14d"]
    X_test, y_test = test_df[feature_cols], test_df["will_fail_14d"]

    pos_count = int(y_train.sum())
    neg_count = int(len(y_train) - pos_count)
    scale_pos_weight = max(1.0, neg_count / max(1, pos_count))

    print(
        f"Train rows: {len(X_train):,} (positives: {pos_count:,}) | "
        f"Test rows: {len(X_test):,} (positives: {int(y_test.sum()):,})"
    )

    model = lgb.LGBMClassifier(
        n_estimators=400,
        learning_rate=0.04,
        num_leaves=31,
        subsample_for_bin=50000,
        colsample_bytree=0.8,
        subsample=0.8,
        scale_pos_weight=scale_pos_weight,
        random_state=42,
        n_jobs=-1,
    )

    model.fit(
        X_train,
        y_train,
        eval_set=[(X_test, y_test)],
        callbacks=[lgb.early_stopping(stopping_rounds=30, verbose=False)],
    )

    y_prob = model.predict_proba(X_test)[:, 1]
    pr_auc = average_precision_score(y_test, y_prob)
    roc_auc = roc_auc_score(y_test, y_prob)

    fpr, tpr, _ = roc_curve(y_test, y_prob)
    valid_idx = np.where(fpr <= 0.01)[0]
    recall_at_1pct_fpr = float(tpr[valid_idx[-1]]) if len(valid_idx) > 0 else 0.0

    print("\n--- Evaluation Metrics (Chronological Holdout) ---")
    print(f"PR-AUC:            {pr_auc:.4f}")
    print(f"ROC-AUC:           {roc_auc:.4f}")
    print(f"Recall @ 1% FPR:   {recall_at_1pct_fpr:.4f}")

    # Save Precision-Recall plot for GitHub README
    precision, recall, _ = precision_recall_curve(y_test, y_prob)
    plt.figure(figsize=(7, 5))
    plt.plot(recall, precision, linewidth=2, label=f"LightGBM (PR-AUC = {pr_auc:.3f})")
    plt.xlabel("Recall (Fraction of Failing Drives Caught)")
    plt.ylabel("Precision")
    plt.title("14-Day Disk Failure Prediction - Precision-Recall Curve")
    plt.grid(alpha=0.3)
    plt.legend()
    plt.tight_layout()
    plt.savefig(PLOT_PATH, dpi=150)
    print(f"Saved PR curve to {PLOT_PATH}")

    os.makedirs(os.path.dirname(MODEL_PATH), exist_ok=True)
    joblib.dump(
        {
            "model": model,
            "feature_cols": feature_cols,
            "metrics": {
                "pr_auc": round(float(pr_auc), 4),
                "roc_auc": round(float(roc_auc), 4),
                "recall_at_1pct_fpr": round(recall_at_1pct_fpr, 4),
            },
        },
        MODEL_PATH,
    )
    print(f"Saved model bundle to {MODEL_PATH}")


if __name__ == "__main__":
    train()