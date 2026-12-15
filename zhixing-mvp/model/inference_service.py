"""Shared CNN loading and prediction for the online service and the CLI."""
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from time import perf_counter

from model.input_spec import LABELS, PREPROCESS_VERSION, SAMPLE_RATE, WINDOW_SIZE


DEFAULT_WEIGHTS = Path(__file__).resolve().with_name("best.pt")


class WaveformError(ValueError):
    def __init__(self, code, message, status):
        super().__init__(message)
        self.code = code
        self.status = status


def load_model_once(model_path=DEFAULT_WEIGHTS, device="cpu"):
    import torch
    from model.train import BearingCNN, LABELS as TRAIN_LABELS, WIN

    if tuple(TRAIN_LABELS) != LABELS or WIN != WINDOW_SIZE:
        raise ValueError("Model training labels or window length differ from the serving contract")
    net = BearingCNN().to(device)
    net.load_state_dict(torch.load(model_path, map_location=device, weights_only=True), strict=True)
    return net.eval()


def predict_with_model(model, x):
    import numpy as np
    import torch

    # The original CLI uses the latest window and left pads shorter signals.
    x = np.asarray(x, dtype=np.float32)
    seg = x[-WINDOW_SIZE:] if len(x) >= WINDOW_SIZE else np.pad(x, (WINDOW_SIZE - len(x), 0))
    with torch.inference_mode():
        tensor = torch.from_numpy(seg[None, None, :]).to(next(model.parameters()).device)
        probabilities = torch.softmax(model(tensor), dim=1)[0].cpu().numpy()
    if len(probabilities) != len(LABELS) or not np.isfinite(probabilities).all():
        raise ValueError("Model returned invalid probabilities")
    winner = int(probabilities.argmax())
    return LABELS[winner], float(probabilities[winner]), dict(zip(LABELS, map(float, probabilities)))


def read_registered_wave(case):
    import numpy as np

    if case.sampling_rate != SAMPLE_RATE:
        raise WaveformError("invalid_sampling_rate", f"样本采样率需要为 {SAMPLE_RATE} Hz", 422)
    try:
        # Use the registered file. Only a matching snapshot may reach the model.
        raw = case.wave_path.read_bytes()
    except FileNotFoundError as exc:
        raise WaveformError("wave_missing", "场次波形文件缺失", 404) from exc
    except OSError as exc:
        raise WaveformError("wave_unavailable", "场次波形无法读取", 503) from exc
    if sha256(raw).hexdigest() != case.wave_sha256:
        raise WaveformError("wave_changed", "场次波形已更改，请重启服务并创建新场次", 409)
    try:
        x = np.loadtxt(BytesIO(raw), delimiter=",", dtype=np.float32, encoding="utf-8-sig")
    except ValueError as exc:
        raise WaveformError("invalid_wave", "波形数据格式不正确", 422) from exc
    if x.ndim != 1 or len(x) < WINDOW_SIZE or not np.isfinite(x).all():
        raise WaveformError("invalid_wave", "波形需要包含足够的有限数值", 422)
    return x


class InferenceService:
    """Keep the verified checkpoint resident for the lifetime of the HTTP service."""

    def __init__(self, model_path=DEFAULT_WEIGHTS):
        import numpy as np
        from scipy import signal
        from export_cases import RPM_BY_LOAD, features

        weights = Path(model_path).read_bytes()
        self.model_sha256 = sha256(weights).hexdigest()
        self.model_version = "bearing-cnn-v1-" + self.model_sha256[:16]
        self.model = load_model_once(BytesIO(weights))
        self._features = features
        self._rpm_by_load = RPM_BY_LOAD

        # Verify a forward pass and the Hilbert dependency before reporting ready.
        signal.hilbert(np.zeros(2))
        predict_with_model(self.model, np.zeros(WINDOW_SIZE, dtype=np.float32))

    def diagnose(self, case):
        x = read_registered_wave(case)

        started = perf_counter()
        label, confidence, probs = predict_with_model(self.model, x)
        elapsed = (perf_counter() - started) * 1000
        return {
            "label_pred": label,
            "confidence": confidence,
            "probs": probs,
            "features": self._features(x, self._rpm_by_load[case.load_hp], case.sampling_rate),
            "inference_ms": round(elapsed, 3),
            "sampling_rate": case.sampling_rate,
            "input_length": len(x),
            "window_samples": x[-WINDOW_SIZE:].tolist(),
            "model_version": self.model_version,
            "preprocess_version": PREPROCESS_VERSION,
            "provenance": {"dataset": case.dataset, "synthetic": case.synthetic},
        }
