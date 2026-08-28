let effects = {
  soundEnabled: true,
  volume: 0.65,
  hapticsEnabled: true
};

let audioContext;
let masterGain;
const boardKeyboardGuards = new WeakMap();

export function installBoardKeyboardGuard(element) {
  if (!element || boardKeyboardGuards.has(element)) {
    return;
  }

  const handler = event => {
    if (event.target?.closest?.(".hex-cell") &&
        ["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown"].includes(event.key)) {
      event.preventDefault();
    }
  };
  element.addEventListener("keydown", handler);
  boardKeyboardGuards.set(element, handler);
}

export function removeBoardKeyboardGuard(element) {
  const handler = element ? boardKeyboardGuards.get(element) : null;
  if (!handler) {
    return;
  }

  element.removeEventListener("keydown", handler);
  boardKeyboardGuards.delete(element);
}

function context() {
  if (!effects.soundEnabled) {
    return null;
  }

  const AudioContext = window.AudioContext || window.webkitAudioContext;
  if (!AudioContext) {
    return null;
  }

  if (!audioContext) {
    audioContext = new AudioContext();
    masterGain = audioContext.createGain();
    masterGain.gain.value = effects.volume;
    masterGain.connect(audioContext.destination);
  }

  if (audioContext.state === "suspended") {
    void audioContext.resume();
  }

  return audioContext;
}

function tone(frequency, start, duration, gain = 0.09, type = "sine") {
  const ctx = context();
  if (!ctx || !masterGain) {
    return;
  }

  const oscillator = ctx.createOscillator();
  const envelope = ctx.createGain();
  oscillator.type = type;
  oscillator.frequency.setValueAtTime(frequency, start);
  envelope.gain.setValueAtTime(0.0001, start);
  envelope.gain.exponentialRampToValueAtTime(Math.max(0.0002, gain), start + 0.012);
  envelope.gain.exponentialRampToValueAtTime(0.0001, start + duration);
  oscillator.connect(envelope);
  envelope.connect(masterGain);
  oscillator.start(start);
  oscillator.stop(start + duration + 0.025);
}

export function storageGet(key) {
  try {
    const value = window.localStorage.getItem(key);
    return {
      succeeded: true,
      found: value !== null,
      value
    };
  } catch {
    return {
      succeeded: false,
      found: false,
      value: null
    };
  }
}

export function storageAvailable(probeKey) {
  try {
    window.localStorage.setItem(probeKey, "1");
    window.localStorage.removeItem(probeKey);
    return true;
  } catch {
    return false;
  }
}

export function storageSet(key, value) {
  try {
    window.localStorage.setItem(key, value);
    return true;
  } catch {
    return false;
  }
}

export function storageRemove(key) {
  try {
    window.localStorage.removeItem(key);
    return true;
  } catch {
    return false;
  }
}

export function getClientPreferences() {
  return {
    prefersReducedMotion: window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false,
    prefersHighContrast: window.matchMedia?.("(prefers-contrast: more)").matches ?? false,
    prefersDarkScheme: window.matchMedia?.("(prefers-color-scheme: dark)").matches ?? false
  };
}

export function configureEffects(preferences) {
  effects = {
    soundEnabled: Boolean(preferences.soundEnabled),
    volume: Math.min(1, Math.max(0, Number(preferences.volume) || 0)),
    hapticsEnabled: Boolean(preferences.hapticsEnabled)
  };

  if (masterGain) {
    masterGain.gain.setTargetAtTime(effects.volume, audioContext.currentTime, 0.02);
  }
}

export function applyVisualPreferences(reduceMotion, highContrast) {
  document.documentElement.dataset.reduceMotion = Boolean(reduceMotion).toString();
  document.documentElement.dataset.highContrast = Boolean(highContrast).toString();
}

export function playCue(cue, strength = 1) {
  const ctx = context();
  if (!ctx) {
    return;
  }

  const now = ctx.currentTime;
  const weight = Math.min(1.4, Math.max(0.35, Number(strength) || 1));

  switch (cue) {
    case "select":
      tone(392, now, 0.08, 0.035 * weight, "sine");
      break;
    case "rotate":
      tone(330, now, 0.07, 0.035 * weight, "triangle");
      tone(440, now + 0.035, 0.08, 0.025 * weight, "triangle");
      break;
    case "place":
      tone(196, now, 0.13, 0.055 * weight, "sine");
      tone(294, now + 0.025, 0.14, 0.04 * weight, "triangle");
      break;
    case "agreement":
      tone(523.25, now, 0.18, 0.045 * weight, "sine");
      break;
    case "resolve":
      tone(392, now, 0.24, 0.055 * weight, "sine");
      tone(523.25, now + 0.04, 0.28, 0.05 * weight, "sine");
      tone(659.25, now + 0.08, 0.32, 0.045 * weight, "sine");
      break;
    case "complete":
      [261.63, 329.63, 392, 523.25].forEach((note, index) => {
        tone(note, now + index * 0.075, 0.42, 0.045 * weight, "sine");
      });
      break;
    case "undo":
      tone(392, now, 0.1, 0.03 * weight, "triangle");
      tone(293.66, now + 0.045, 0.11, 0.025 * weight, "triangle");
      break;
    case "error":
      tone(146.83, now, 0.14, 0.035 * weight, "square");
      break;
  }
}

export function playResolution(waveSizes) {
  const ctx = context();
  if (!ctx || !Array.isArray(waveSizes)) {
    return;
  }

  const scale = [261.63, 293.66, 349.23, 392, 440, 523.25, 587.33];
  const now = ctx.currentTime;
  waveSizes.slice(0, 10).forEach((size, wave) => {
    const start = now + wave * 0.12;
    const voices = Math.min(3, Math.max(1, Number(size) || 1));
    for (let voice = 0; voice < voices; voice += 1) {
      const note = scale[(wave * 2 + voice * 2) % scale.length];
      tone(note, start + voice * 0.018, 0.3, 0.045 / Math.sqrt(voices), "sine");
    }
  });
}

export function vibrate(pattern) {
  if (!effects.hapticsEnabled || typeof navigator.vibrate !== "function") {
    return;
  }

  navigator.vibrate(Array.from(pattern ?? []).slice(0, 12).map(value => Math.min(120, Math.max(0, value))));
}

export async function share(content) {
  const payload = {
    title: content.title,
    text: content.text,
    ...(content.url ? { url: content.url } : {})
  };

  if (typeof navigator.share === "function") {
    try {
      await navigator.share(payload);
      return "shared";
    } catch (error) {
      return error?.name === "AbortError" ? "cancelled" : "unavailable";
    }
  }

  if (navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText([content.text, content.url].filter(Boolean).join("\n"));
      return "copied";
    } catch {
      return "unavailable";
    }
  }

  return "unavailable";
}
