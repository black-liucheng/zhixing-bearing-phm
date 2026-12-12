"""Inspection charts computed from the session's registered drive-end signal."""
from model.inference_service import read_registered_wave
from model.input_spec import WINDOW_SIZE
from .errors import ScenarioError


# Orders from CWRU's 6205-2RS drive-end bearing table.
# Its rolling-element order is the passage/impact rate (2 x BSF).
REFERENCES = {
    "outer": ("BPFO", 3.5848),
    "inner": ("BPFI", 5.4152),
    "rollers": ("2×BSF", 4.7135),
    "cage": ("FTF", 0.39828),
}


def build_signal_view(case, part):
    try:
        import numpy as np
        from scipy.signal import hilbert, stft
        from export_cases import RPM_BY_LOAD
    except ImportError as exc:
        raise ScenarioError("signal_unavailable", "本机缺少图谱计算依赖", 503) from exc

    signal = read_registered_wave(case)[-WINDOW_SIZE:].astype(np.float64)
    signal -= signal.mean()
    fs = case.sampling_rate
    rpm = RPM_BY_LOAD[case.load_hp]
    reference, order = REFERENCES[part]
    reference_hz = rpm / 60 * order

    frequencies, times, plane = stft(signal, fs=fs, window="hann", nperseg=128, noverlap=112,
                                    boundary=None, padded=False)
    magnitude = np.abs(plane)
    db = 20 * np.log10(np.clip(magnitude / max(magnitude.max(), 1e-15), 10**(-48 / 20), 1))
    colors = np.rint((db + 48) * 255 / 48).astype(int)

    envelope = np.abs(hilbert(signal))
    envelope -= envelope.mean()
    spectrum = np.abs(np.fft.rfft(envelope * np.hanning(len(envelope))))
    envelope_hz = np.fft.rfftfreq(len(envelope), 1 / fs)
    mask = envelope_hz <= 800
    spectrum /= max(spectrum.max(), 1e-15)

    return {
        "signal_version": "cwru-review-signal-v1",
        "part": part,
        "source_type": case.dataset,
        "synthetic": case.synthetic,
        "sampling_rate": fs,
        "input_samples": len(signal),
        "rpm": rpm,
        "reference_code": reference,
        "reference_hz": round(reference_hz, 2),
        "time_ms": (times * 1000).round(2).tolist(),
        "frequency_hz": frequencies.round(2).tolist(),
        "stft_colors": colors.ravel().tolist(),
        "min_db": -48,
        "envelope_hz": envelope_hz[mask].round(2).tolist(),
        "envelope_amplitude": spectrum[mask].round(5).tolist(),
        "resolution_hz": round(fs / len(signal), 2),
    }
