"""Read and verify the local case library independently of model dependencies."""
from dataclasses import dataclass
from hashlib import sha256
import json
import math
from pathlib import Path


POSITIONS = ("1L", "1R", "2L", "2R")
# Match the training and CLI inference code. The live model loader must check this contract.
LABELS = ("normal", "inner", "outer", "ball")
WINDOW_SIZE = 1024
SAMPLE_RATE = 12000


@dataclass(frozen=True)
class Case:
    case_id: str
    label: str
    dataset: str
    synthetic: bool
    sampling_rate: int
    load_hp: int
    record: int
    wave_path: Path
    wave_sha256: str
    input_length: int


@dataclass(frozen=True)
class Registry:
    cases: tuple[Case, ...]
    fixed_case_ids: tuple[str, ...]
    version: str
    issues: tuple[str, ...]


def read_case(folder: Path) -> Case:
    meta_file, wave_file = folder / "meta.json", folder / "wave.csv"
    if folder.is_symlink() or any(path.resolve().parent != folder for path in (meta_file, wave_file)):
        raise ValueError("case files must stay inside the case directory")
    meta = json.loads(meta_file.read_text(encoding="utf-8-sig"))
    if not isinstance(meta, dict) or meta.get("case_id") != folder.name:
        raise ValueError("metadata case_id must match the case directory")
    if meta.get("label") not in LABELS:
        raise ValueError("unsupported label")
    if type(meta.get("sampling_rate")) is not int or meta["sampling_rate"] != SAMPLE_RATE:
        raise ValueError(f"expected {SAMPLE_RATE} Hz")
    if meta.get("position") not in POSITIONS:
        raise ValueError("missing or invalid source position")
    if type(meta.get("load_hp")) is not int or not 0 <= meta["load_hp"] <= 3:
        raise ValueError("missing or invalid load_hp")
    if type(meta.get("record")) is not int or meta["record"] <= 0:
        raise ValueError("missing or invalid source record")

    dataset, synthetic = meta.get("dataset"), meta.get("synthetic", False)
    if type(synthetic) is not bool or dataset != ("CWRU-derived" if synthetic else "CWRU"):
        raise ValueError("unsupported dataset or inconsistent synthetic flag")
    source = meta.get("source")
    if synthetic and (not isinstance(source, str) or not source.strip()):
        raise ValueError("derived data needs a source description")

    raw = wave_file.read_bytes()
    samples = [line.strip() for line in raw.decode("utf-8-sig").splitlines() if line.strip()]
    if len(samples) < WINDOW_SIZE:
        raise ValueError(f"waveform must have at least {WINDOW_SIZE} samples")
    if not all(math.isfinite(float(sample)) for sample in samples):
        raise ValueError("waveform contains non-finite values")
    return Case(folder.name, meta["label"], dataset, synthetic, SAMPLE_RATE, meta["load_hp"],
                meta["record"], wave_file, sha256(raw).hexdigest(), len(samples))


def demo_bindings(path: Path, known_cases: set[str]) -> tuple[str, ...]:
    scenario = json.loads(path.read_text(encoding="utf-8-sig"))
    bindings = scenario["bindings"]
    if not isinstance(bindings, list) or len(bindings) != len(POSITIONS):
        raise ValueError("fixed demo must bind four positions")
    by_position = {binding["position"]: binding["case_id"] for binding in bindings}
    if set(by_position) != set(POSITIONS) or len(set(by_position.values())) != len(POSITIONS):
        raise ValueError("fixed demo must have distinct positions and cases")
    if not set(by_position.values()) <= known_cases:
        raise ValueError("fixed demo contains an unavailable case")
    return tuple(by_position[position] for position in POSITIONS)


def load_registry(data_dir: Path) -> Registry:
    data_dir = data_dir.resolve()
    cases = []
    issues = []
    try:
        folders = sorted((data_dir / "cases").iterdir())
    except OSError as exc:
        issues.append(f"cases: {exc}")
        folders = []
    for folder in folders:
        if not folder.is_dir():
            continue
        try:
            cases.append(read_case(folder))
        except (OSError, ValueError) as exc:
            issues.append(f"{folder.name}: {exc}")
    try:
        fixed = demo_bindings(data_dir / "scenario.json", {case.case_id for case in cases})
    except (OSError, ValueError, TypeError, KeyError) as exc:
        issues.append(f"fixed_demo: {exc}")
        fixed = ()
    manifest = [(c.case_id, c.label, c.dataset, c.synthetic, c.sampling_rate, c.load_hp, c.record,
                 c.wave_sha256) for c in cases]
    digest = sha256(json.dumps([manifest, fixed], separators=(",", ":")).encode()).hexdigest()
    return Registry(tuple(cases), fixed, f"cases-v1-{digest[:16]}", tuple(issues))
