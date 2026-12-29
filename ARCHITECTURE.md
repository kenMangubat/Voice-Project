# Clarity: Architecture Design

|                    |                                                                                                                                                             |
| ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Status**         | **Approved v1.0** (Updated with your 3 plan changes, quality bar, and working agreements. Beginning Week 1 at the download/install approval gate.)          |
| **Date**           | 2026-12-29                                                                                                                                                  |
| **Target machine** | Intel i5-1240P (4P + 8E cores, 16 threads), 16 GB RAM, Iris Xe iGPU, no NPU, Windows 11 Pro                                                                 |
| **IDE**            | Antigravity IDE (Visual Studio is **not** installed and **not** required)                                                                                   |
| **Timeline**       | **1 Month (4 Weeks)** — Must-haves built in Weeks 1–3, tested & fixed first in Week 4; Experimental Live Repair & Colab start only if all 4 must-haves pass |
| **Project root**   | `D:\Antigravity\Voice Project` (everything lives here unless listed in [§17](#17-keeping-everything-inside-the-project-folder))                             |

---

## 1. Summary

Clarity is a Windows desktop application in C# that sits between your physical microphone and apps like Google Meet, OBS, or a voice recorder. Within your **1-month timeline**, Clarity separates **four protected Must-Haves** from **one non-blocking Experimental track**:

| Track                            | Feature                                          | Goal Served                                                                                                                                                                      | How much of the output is your _real_ voice                                             |
| -------------------------------- | ------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------- |
| **Must-Have 1**                  | **Clarity Microphone (via VB-CABLE)**            | Appear as a selectable mic in Google Meet & other apps                                                                                                                           | 100%                                                                                    |
| **Must-Have 2**                  | **Voice Cleanup (Clean Mode)**                   | Real-time noise suppression, voice EQ, **Quiet/Shy Voice Lift** (upward compression), and **Loud/Angry Peak Protection** (limiter)                                               | 100%                                                                                    |
| **Must-Have 3**                  | **Voice Training Recordings (Training Studio)**  | Guided recording across your full vocal range (quiet/shy to normal to loud/high-pitched/intense) and trilingual speech (English + Cebuano + Tagalog)                             | 100% (recordings)                                                                       |
| **Must-Have 4**                  | **Pronunciation Practice & Confidence Tracking** | Intelligibility-first English pronunciation feedback across any vocal delivery, leaving Cebuano & Tagalog untouched, with drills & before/after progress                         | 100%                                                                                    |
| **Experimental (Week 4, gated)** | **Live Repair (Hotkey-Gated, Off by Default)**   | Selective replacement of high-confidence mispronounced English trouble words during live calls/streams using a fixed delay buffer — **started only after all 4 Must-Haves pass** | ~90–99% (only flagged English words are spliced from your voice bank or personal model) |

The core rule for any repair remains **Selective Word Repair**: Clarity never regenerates your entire speech stream. It passes your real audio through and swaps _only_ specific English words it is certain you mispronounced—preferring your own recorded clear takes first, verifying speaker similarity and pitch/loudness match, and **always falling back to your untouched original audio whenever uncertain**.

---

## 2. Locked-In Decisions & System Check

### 2.1 Your Decisions

| Area                      | Decision                                                                                                                                                            | Architectural Effect                                                                                                                                                                    |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Users & Licensing**     | Just you for now (personal/portfolio), keeping the option to publish later                                                                                          | Core uses permissive licenses only (MIT, Apache-2.0, BSD, CC-BY). Non-commercial checkpoints stay out of core ([§14](#14-models-libraries-and-datasets-verified-licenses))              |
| **Languages**             | **English mixed with Cebuano and Tagalog** ("BisTaglish" trilingual code-switching)                                                                                 | Triple-gate **English-Only Guard** ([§8.4](#84-trilingual-code-switching-policy-english--cebuano--tagalog)). Cebuano and Tagalog words are detected and never scored or altered         |
| **Pronunciation Target**  | Keep your natural accent; make every English word easy to understand                                                                                                | **Intelligibility-first scoring** ([§8.3](#83-intelligibility-first-scoring--personal-error-profile)): flags minimal-pair word confusions and dropped sounds, not Filipino accent color |
| **Vocal Delivery**        | Understand your words **however you speak**—quiet/low/shy, normal, loud/high-pitched/angry, fast, or slow—while keeping your own voice                              | **Continuous Vocal-Delivery Normalization & Coverage** ([§8.2](#82-understanding-your-words-however-you-speak-continuous-vocal-delivery)), replacing rigid 4-emotion buckets            |
| **IDE & Toolchain**       | **Antigravity IDE** + portable `.NET 10 LTS` inside `tools\dotnet\`                                                                                                 | No Visual Studio install needed ([§2.2](#22-read-only-system-check-results), [§13](#13-technology-stack--antigravity-ide-setup))                                                        |
| **Timeline & Priorities** | **1 Month (4 Weeks)**. Must-haves: VB-CABLE mic, Clean Mode, Training Studio, Pronunciation Practice. Live correction is experimental and must not block must-haves | Lean 2-process architecture, 4-week schedule with weekly test gates and an explicit **Cut Ladder** ([§19](#19-1-month-week-by-week-plan-testing--cut-ladder))                           |
| **Live Repair Default**   | **Off by default in meetings**; turned on per call via a global hotkey                                                                                              | Hotkey state machine with unmistakable visual indicator and instant bypass ([§11.2](#112-meeting-safety--hotkey-states))                                                                |
| **Cloud Training**        | **Google Colab** (free GPU) for model training only; delete cloud data afterwards; all daily/live use runs offline on laptop                                        | Single self-contained Colab notebook + encrypted/zipped export bundle + post-run deletion checklist ([§10.4](#104-google-colab-training-workflow))                                      |
| **Virtual Mic**           | **VB-CABLE** renamed to `"Clarity Microphone"`                                                                                                                      | Installed in Week 1 after your OK; custom kernel driver deferred beyond Month 1 ([§12](#12-virtual-microphone))                                                                         |

### 2.2 Read-Only System Check Results (Checked 2026-12-29)

Before updating this plan, I inspected your machine without modifying or installing anything:

| Check                                                                                         | Result on Your Laptop                  | Plan Impact                                                                                                                                                                                                                             |
| --------------------------------------------------------------------------------------------- | -------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Visual Studio** (`C:\Program Files\Microsoft Visual Studio`, `(x86)`, `vswhere.exe`, `D:\`) | **Not installed**                      | **Do not install Visual Studio.** It weighs 8–20+ GB on `C:\` and is unnecessary because you use Antigravity IDE. We will install the portable `.NET 10 LTS` SDK (~220 MB) directly inside `D:\Antigravity\Voice Project\tools\dotnet\` |
| **Global .NET SDK** (`dotnet` on PATH, `C:\Program Files\dotnet`)                             | **Not installed**                      | Handled completely by portable `.NET 10 LTS` inside `tools\dotnet\`                                                                                                                                                                     |
| **Git**                                                                                       | **Installed** (`git 2.56.1.windows.2`) | Ready to use immediately; no install needed                                                                                                                                                                                             |
| **Visual C++ Runtime** (`vcruntime140.dll`, `vcruntime140_1.dll`)                             | **Installed** (in `System32`)          | Required by ONNX Runtime / `sherpa-onnx`; already present, no external install needed                                                                                                                                                   |
| **VB-CABLE** (`C:\Program Files\VB\CABLE`)                                                    | **Not installed yet**                  | **The only system-wide installation required on your laptop** for the 1-month build (Week 1, with your explicit approval first)                                                                                                         |

---

## 3. Reality Check: Your Plan in a 1-Month Timeline

Legend: ✅ realistic in 1 month · ⚠️ realistic with clear bounds · ❌ unrealistic in 1 month _as unbounded_

| #   | Goal / Plan Item                                                                            | Verdict                                                                                 | Plain Explanation for a 1-Month Schedule                                                                                                                                                                                                                                                                                                                                                                                           |
| --- | ------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | Clarity Microphone via VB-CABLE + Voice Cleanup in Google Meet                              | ✅                                                                                      | Very achievable in **Week 1**. WASAPI + Clean DSP + Quiet/Shy Voice Lift + Peak Limiter gives you an immediately useful mic for daily calls.                                                                                                                                                                                                                                                                                       |
| 2   | Record sentences, vowels, paragraphs + BisTaglish prompts                                   | ✅                                                                                      | Very achievable in **Week 2**. Guided recording with live SNR/clipping checks and automatic word slicing builds your personal dataset cleanly.                                                                                                                                                                                                                                                                                     |
| 3   | Understand your words _however you speak_ (quiet/shy, low, normal, loud/high-pitched/angry) | ✅ (with normalization + range coverage)                                                | Off-the-shelf recognizers fail on very quiet (`-38 LUFS`) or loud/clipped high-pitch speech mainly because of amplitude mismatch and uncalibrated thresholds. Adding an **Analysis Pre-Processor** (adaptive gain + headroom guard) plus **Acoustic Range Coverage** during training makes recognition reliable across your vocal dynamics.                                                                                        |
| 4   | Keep asking for training until it understands you                                           | ⚠️                                                                                      | Works cleanly when tied to **measurable acoustic & phoneme coverage targets** ([§10.2](#102-readiness-when-clarity-stops-asking)) sized for ~20–35 minutes of recordings rather than open-ended nagging.                                                                                                                                                                                                                           |
| 5   | Pronunciation Practice (English only; leave Cebuano & Tagalog untouched)                    | ✅ (known prompts) / ⚠️ (free speech)                                                   | In **Practice Mode** where prompt text is known (including tagged BisTaglish practice sentences), accuracy is high and reliable by **Week 3**. In spontaneous unscripted BisTaglish, word-level language detection is harder, so our triple-gate guard errs strictly on **"when in doubt, treat as Cebuano/Tagalog and do not touch."**                                                                                            |
| 6   | Live pronunciation correction during calls & streams in your own voice                      | ❌ "fix any random word live" / ⚠️ "experimental Week 4 fix for personal trouble words" | Full real-time generative accent conversion on an i5-1240P CPU in 1 month is not realistic. What **is** realistic as a Week 4 experimental feature is **Bank-First Live Repair**: fixing words from your personal trouble-word list using your own pre-recorded clear takes (prosody-matched in `<50 ms`), optionally backed by a Colab-trained personal voice model, with a fixed 2–5 s delay and **off by default in meetings**. |
| 7   | Output stays 100% your own voice (never robotic or another person)                          | ✅ Clean & Practice · ⚠️ Experimental Live Repair                                       | Clean and Practice never synthesize audio. In Experimental Live Repair, using your own recorded clear word takes first—and blocking any synthetic repair that fails speaker-similarity or pitch/loudness matching—prevents robotic splices.                                                                                                                                                                                        |

---

## 4. Key Risks and Mitigations

| Risk                                                                                                                               | Impact      | Likelihood               | Mitigation                                                                                                                                                                                                                                                                                                            |
| ---------------------------------------------------------------------------------------------------------------------------------- | ----------- | ------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **1-month schedule overrun** blocks core features                                                                                  | **High**    | High (if unmanaged)      | Strict **Must-Have priority**: Week 4 tests and fixes all four Must-Haves first before starting Experimental Live Repair or Colab. If any target can't be met in 1 month, stop and present options ([§19.3](#193-options-if-we-fall-behind-never-auto-cut))—never quietly drop features or lower targets.             |
| **Cebuano or Tagalog words misheard as broken English** (e.g., _"mao gyud"_, _"bitaw"_, _"naman"_) and falsely flagged or repaired | **High**    | Medium–High              | Triple-gate **English-Only Guard**: Cebuano + Tagalog lexicon/particle/affix filter + short-homograph context rule (`man`, `ba`, `pa`, `na`, `to`) + high-confidence ASR/phoneme agreement + personal trouble-word whitelist in Live Repair ([§8.4](#84-trilingual-code-switching-policy-english--cebuano--tagalog)). |
| **Quiet ("shy") or loud/high-pitched ("angry") speech degrades recognition** or triggers false mispronunciation flags              | Medium–High | Medium                   | Separate **Analysis Pre-Processor** normalizes loudness to `-23 LUFS` before ASR/phoneme models without changing listener dynamics; Training Studio requires samples across quiet, normal, and loud/high-pitched quadrants ([§8.2](#82-understanding-your-words-however-you-speak-continuous-vocal-delivery)).        |
| **Spliced word mismatches emotional delivery** (e.g., calm word spliced into a loud, angry sentence)                               | Medium      | Medium                   | Prosody matcher scales F0 and LUFS to the surrounding phrase; if the pitch shift required exceeds `±4 semitones` or energy differs too sharply, **abort repair and pass original audio** ([§9.2](#92-prosody-matching--splicing-rules)).                                                                              |
| **Clarity UI or ML crashes mid-meeting** and silences your mic                                                                     | **High**    | Low–Medium               | `Clarity.AudioHost` is a tiny standalone real-time process with zero ML dependencies. If `Clarity.App` closes or crashes, Clean microphone audio continues uninterrupted to VB-CABLE.                                                                                                                                 |
| **Delayed auditory feedback** makes you stumble over your own words                                                                | **High**    | Certain if misconfigured | Local headphone monitor is **zero-delay Clean audio or muted**—never the delayed Live Repair buffer.                                                                                                                                                                                                                  |
| **Phoneme model (`wav2vec2-xlsr-53`, ~300M params) is slow on CPU**                                                                | Medium      | Medium                   | Benchmark int8 CPU vs. OpenVINO Iris Xe iGPU on Day 15; only run CTC phoneme alignment on English words within the target prompt or words flagged by fast ASR confidence.                                                                                                                                             |

---

## 5. Explicit Scope Adjustments for 1 Month

Your three goals (clear voice, clear pronunciation, voice confidence) and your four Must-Haves are **100% preserved**. To fit honestly inside **4 weeks** without cutting corners on quality:

1. **Lean 2-process runtime instead of 3 processes:** `Clarity.AudioHost` (crash-isolated real-time mic + Clean DSP + splicer) + `Clarity.App` (WPF UI + background ONNX inference), talking over a single Named Pipe + shared-memory ring buffer. Eliminates gRPC/microservice overhead while keeping your microphone crash-proof.
2. **Continuous Vocal-Range Engine instead of acted emotion boxes:** Rather than building separate models for "normal", "shy", and "angry", Clarity uses acoustic input normalization, range-calibrated prompts, and prosody-aware scoring so it understands you across any pitch, volume, or intensity.
3. **Bank-First Repair before Generative TTS in Week 4:** Experimental Live Repair uses your own recorded clear word takes (Pronunciation Bank) first, and adds Colab-trained personal TTS/RVC second if schedule budget remains.
4. **Three non-essential features moved to Post-Month-1 Roadmap** so Must-Haves ship cleanly:
   - _Custom kernel virtual audio driver_ (VB-CABLE handles Month 1).
   - _Separate floating Live Coach call overlay_ (Practice Mode + tray status pill cover Month 1).
   - _Full-file multi-track offline "Polish" audio editor_ (Practice Mode already lets you replay takes and compare against your best take).

---

## 6. Product Design: Modes & Confidence Features

```mermaid
flowchart LR
    CL["1. Clean Mode<br/>(Week 1 Must-Have)<br/>Denoise + Quiet Lift + Limiter"] --> MIC["Clarity Microphone<br/>(VB-CABLE in Google Meet)"]
    TS["2. Training Studio<br/>(Week 2 Must-Have)<br/>Vocal Range + BisTaglish Prompts"] --> PR["3. Pronunciation Practice<br/>(Week 3 Must-Have)<br/>Intelligibility Feedback + Drills"]
    TS --> BANK["Personal Pronunciation Bank<br/>+ Colab Voice Model (Week 4)"]
    PR --> BANK
    BANK -.->|"Hotkey ON (Off by default)"| LR["4. Experimental Live Repair<br/>(Week 4 Non-Blocking)<br/>Fixed Delay D + Own-Voice Gate"]
    LR -.-> MIC
```

| Mode                       | Scope                     | Alters Mic Audio?                           | Added Delay                                                         | What It Does                                                                                                                                                                                                                                     |
| -------------------------- | ------------------------- | ------------------------------------------- | ------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Clean Mode**             | **Must-Have (Week 1)**    | DSP cleanup only (100% your real voice)     | `45 ms` stretch target _(real end-to-end delay measured in Week 1)_ | Neural noise suppression (DeepFilterNet3), high-pass filter, clarity EQ, **Quiet/Shy Voice Lift** (gentle upward compressor so soft speech is clear without straining), and **Loud/Angry Peak Limiter** (prevents clipping when loud/intense).   |
| **Training Studio**        | **Must-Have (Week 2)**    | No (records takes)                          | n/a                                                                 | Guided short sessions covering vowels, minimal pairs, sentences, paragraphs, and BisTaglish sentences across your vocal range (quiet/soft, conversational, projected/loud/high-pitched, fast/slow) with instant audio QA and readiness meters.   |
| **Pronunciation Practice** | **Must-Have (Week 3)**    | No                                          | Feedback in ~0.5–1.5 s                                              | Read prompts or speak practice phrases; see word- and phoneme-level intelligibility scores (English scored, Cebuano/Tagalog ignored); compare your current take side-by-side with your clearest personal take; run adaptive trouble-word drills. |
| **Live Repair**            | **Experimental (Week 4)** | Yes — _only_ verified English trouble words | Fixed `D` (e.g. `2.5–5.0 s`)                                        | **Off by default in meetings.** Activated per call via hotkey. Buffers audio by `D` seconds and splices clear replacements for high-confidence English trouble words that pass the Own-Voice & Prosody gates.                                    |
| **Instant Bypass**         | **Must-Have (Week 1)**    | No (raw/clean passthrough)                  | 0 ms extra                                                          | Global panic hotkey immediately disables repair/processing without dropping the call.                                                                                                                                                            |

**Confidence Builders (Goal 3 — built into Clean, Studio, and Practice):**

- **Before / After Self-Proof:** One-click playback comparing your Week 1 baseline takes against your latest clear takes—hearing _yourself_ speak clearly is the fastest way to build vocal confidence.
- **Quiet-to-Confident Projection Meter:** Live visual loudness zone showing when your voice drops into an hard-to-hear murmur vs. a clear conversational level, while Clean Mode's upward compressor gently supports you in calls.
- **Mastered Trouble-Words Counter & Phoneme Map:** Concrete visual proof of words and sounds moving from "Unclear" to "Mastered."
- **Meeting Rehearsal Card:** Paste 3–5 bullet points or sentences before a class/meeting, practice them in 2 minutes, and verify every tough English word is clear before joining the call.

> Clarity is a communication and practice tool, not medical speech therapy. For persistent vocal strain, pain, or clinical speech disorders, consult a licensed speech-language pathologist.

---

## 7. System Architecture

### 7.1 Two-Process Crash-Isolated Runtime

```mermaid
flowchart TB
    subgraph AH["Clarity.AudioHost (Standalone Real-Time Process, C#)"]
        IN["WASAPI Capture<br/>Physical Mic (48 kHz)"] --> CLEAN["Clean DSP Chain<br/>HPF + Denoise + EQ + Quiet Lift + Limiter"]
        CLEAN --> DBUF["Fixed-Delay Ring Buffer<br/>(D = 0 ms in Clean; D = 2.5–5 s in Live Repair)"]
        DBUF --> SPL["Deadline Splicer<br/>(WSOLA crossfade if valid RepairPlan arrived)"]
        SPL --> OUT["WASAPI Render<br/>CABLE Input ('Clarity Microphone')"]
        CLEAN --> SHM["Shared-Memory PCM Tap<br/>(MemoryMappedFile Ring Buffer)"]
    end

    subgraph APP["Clarity.App (WPF UI + Background ONNX Inference, C#)"]
        NORM["Analysis Pre-Processor<br/>(Adaptive -23 LUFS Normalization + De-Clip)"]
        VAD["Silero VAD"] --> ASR["ASR + Timestamps<br/>(Parakeet-TDT / Whisper.net)"]
        ASR --> GUARD["BisTaglish English-Only Guard<br/>(CEB/TL Lexicon + Context + Confidence)"]
        GUARD --> PHON["Phoneme CTC + Forced Alignment<br/>(wav2vec2-espeak + CMUdict)"]
        PHON --> SCORE["Intelligibility Scorer<br/>& Personal Error Profile"]
        SCORE --> UI["WPF Views: Mic Control, Training Studio,<br/>Pronunciation Practice, Progress"]
        SCORE -.->|"Only when Live Repair Hotkey = ON"| REP["Repair Synthesizer<br/>1. Pronunciation Bank (WSOLA/Pitch)<br/>2. Colab Personal TTS/RVC<br/>3. Own-Voice & Prosody Gate"]
    end

    SHM --> NORM --> VAD
    REP -.->|"Named Pipe: RepairPlan + Deadline"| SPL
    UI <-->|"Named Pipe: JSON Control & Levels"| AH
```

Why **two processes** (`AudioHost` + `App`) is the sweet spot for 1 month:

- **Zero dropped calls:** `Clarity.AudioHost` has no UI, no heavy ML graphs, and zero heap allocations on the audio callback thread (MMCSS `"Pro Audio"` priority). Even if you restart `Clarity.App` or an experimental model throws an error, Google Meet keeps receiving uninterrupted Clean audio.
- **Minimal IPC code:** One JSON Named Pipe for control/repair messages and one `MemoryMappedFile` circular PCM buffer—no gRPC proto compilation or multi-service orchestration overhead.

### 7.2 Lean Solution Structure (6 C# Projects)

| Project             | Responsibility                                                                                                                                                                                                                                                                 |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Clarity.Core`      | Domain types, SQLite repository, vocal-range coverage math, BisTaglish lexicon/guard rules, DPAPI encryption, license manifest checker                                                                                                                                         |
| `Clarity.Audio`     | WASAPI device wrapper, Clean DSP chain (HPF, DeepFilterNet3 real-time neural denoiser via official native LADSPA DLL, parametric EQ, upward/downward compressor, limiter, LUFS/F0 estimator, end-to-end latency measurer), shared-memory ring buffer, WSOLA pitch/time splicer |
| `Clarity.Speech`    | Analysis Pre-Processor, Silero VAD, `sherpa-onnx` (Parakeet-TDT + speaker embeddings), `Whisper.net` (multilingual/BisTaglish), `wav2vec2` phoneme ONNX + Viterbi CTC forced aligner, intelligibility scorer, Pronunciation Bank & optional TTS/RVC wrapper                    |
| `Clarity.AudioHost` | Lightweight headless executable hosting `Clarity.Audio` for real-time virtual mic routing                                                                                                                                                                                      |
| `Clarity.App`       | WPF desktop app (MVVM): Mic Dashboard, Training Studio, Pronunciation Practice, Confidence Progress, Experimental Live Repair settings & hotkeys                                                                                                                               |
| `Clarity.Tests`     | xUnit tests: DSP glitch/latency tests, CTC alignment & scorer tests, Cebuano/Tagalog zero-touch guard tests, vocal-range normalization tests                                                                                                                                   |

---

## 8. Pronunciation Engine, Vocal Range & English-Cebuano-Tagalog Handling

### 8.1 Utterance Pipeline

1. **Analysis Pre-Processor (AI Input Only):** Copies raw/cleaned audio from the tap and normalizes utterance loudness to `-23 LUFS` (boosting quiet `-40 LUFS` speech and taming loud `-12 LUFS` speech) while tracking original **F0 (pitch)**, **short-term LUFS (loudness)**, **spectral tilt (vocal effort)**, and **speaking rate**.
2. **Silero VAD:** Segments speech cleanly, using an adaptive energy/probability threshold so quiet/shy trailing syllables are not chopped off.
3. **ASR Pass:**
   - _Practice Mode (known prompt):_ Fast forced check via `Parakeet-TDT 0.6B v2 int8` (`sherpa-onnx`) + tagged prompt tokens.
   - _Free Speech / Code-Switched Speech:_ `Whisper.net` (`whisper-small` int8/OpenVINO, or your Colab-adapted BisTaglish checkpoint) + `Parakeet-TDT` cross-check.
4. **BisTaglish English-Only Guard:** Tags every word `English`, `Cebuano/Tagalog`, or `Uncertain`. Non-English and uncertain words stop here and are marked **Pass-Through (Untouched)**.
5. **Phoneme Recognition & CTC Forced Alignment:** `wav2vec2-xlsr-53-espeak-cv-ft` (ONNX) extracts IPA frame posteriors; C# Viterbi alignment against CMUdict expected phonemes computes per-phoneme Goodness of Pronunciation (**GOP**) and minimal-pair confusion scores.
6. **Intelligibility Scorer:** Outputs per-word status (`Clear`, `Slightly Soft/Fast`, `Confusable / Mispronounced`) and specific articulatory tip (e.g., _"Initial /f/ sounded like /p/ ('fan' → 'pan')"_).

### 8.2 Understanding Your Words However You Speak (Continuous Vocal Delivery)

You noted that _normal, shy, and angry_ are only examples—Clarity must understand your words across your entire vocal range while preserving your own voice. Speech models usually fail on non-neutral speech for three mechanical reasons: **amplitude extremes**, **pitch/rate shifts**, and **narrow training data**. Clarity addresses all three directly:

| Delivery Dimension                                         | Example Speech                                                             | How Clarity Understands Your Words                                                                                                                                                                 | How Clarity Keeps Your Own Voice                                                                                                                                                                                                                                                        |
| ---------------------------------------------------------- | -------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Quiet / Low-Energy ("Shy", tired, late-night)**          | `-38 to -30 LUFS`, breathy, trailing word endings                          | **Analysis Pre-Processor** boosts gain cleanly after noise suppression before VAD/ASR/phoneme models see it; VAD hang-over time extends (`+250 ms`) so soft final consonants aren't clipped.       | **Clean Mode's Quiet Voice Lift** applies gentle upward compression (`+4 to +8 dB` only below `-28 LUFS`) so listeners hear you clearly without losing your natural soft tone.                                                                                                          |
| **Loud / High-Pitched / Tense ("Angry", urgent, excited)** | `-16 to -10 LUFS`, F0 `+5 to +10 semitones` above baseline, pressed timbre | Pre-processor prevents digital clipping; **Intelligibility Scorer normalizes GOP thresholds by pitch/effort bin** so high-pitched vowel formant shifts aren't falsely graded as mispronunciations. | **Clean Mode's Limiter** catches peaks transparently (`-1.0 dBTP`) so your mic never distorts. In Live Repair, if your pitch/intensity is outside the natural splice range (`> ±4 semitones` from available bank/model takes), repair aborts rather than inserting a calm robotic word. |
| **Low-Pitched / Chest Register**                           | F0 `-3 to -6 semitones` below baseline, vocal fry                          | Speaker-normalized pitch tracking + vocal-fry-tolerant CTC alignment prevents false consonant-drop flags.                                                                                          | High-pass filter is set gently (`75–85 Hz`) so boom/rumble is removed without thinning out your low register.                                                                                                                                                                           |
| **Fast or Hesitant Tempo**                                 | Rapid bursts (`> 5.5 syllables/s`) or pauses/fillers                       | CTC alignment adapts frame durations elastically; Practice Mode highlights words blurred purely by speed (_"Clear sound when slower—try slight separation"_).                                      | Live speech timing is never altered.                                                                                                                                                                                                                                                    |

### 8.3 Intelligibility-First Scoring & Personal Error Profile

- **Keep your natural accent:** Clarity does **not** grade how "American" you sound. It scores **lexical intelligibility**:
  1. **Minimal-Pair Confusion Risk:** Did an English phoneme cross the boundary into another English phoneme that changes word meaning (e.g., `/f/↔/p/`, `/v/↔/b/`, `/θ/↔/t/`, `/ð/↔/d/`, `/ɪ/↔/iː/`, `/æ/↔/ɑː/`, dropped final stops)?
  2. **Acoustic Collapse:** Did both phoneme GOP and ASR word confidence drop sharply on an expected English word?
- **Learned from you, not stereotypes:** Clarity maintains a personal phoneme confusion matrix in SQLite updated after every Practice session, plus a **"That sounded fine to me"** one-click button that immediately recalibrates thresholds on words you don't want nagged about.

### 8.4 Trilingual Code-Switching Policy (English + Cebuano + Tagalog)

Because standard speech models have weak zero-shot Cebuano support and tend to hallucinate English look-alikes when you mix **English + Cebuano + Tagalog**, Clarity enforces a strict **Triple-Gate English-Only Guard**:

1. **Gate 1 — Cebuano & Tagalog Lexicon, Particle & Morphology Filter:**
   - Instant pass-through (`Native → Do Not Touch`) for words matching our bundled MIT/in-repo **Tagalog + Cebuano word & particle list** (`stopwords-tl` MIT + curated Cebuano & Tagalog discourse particles: _gyud/jud, gud, bitaw, mao, karon, unsa, ngano, kaayo, lagi, diay, kuan, bay, uy, diri, didto, kinsay, naman, kasi, pala, po, opo, lang, diba, daw/raw, din/rin, muna, talaga, parang, siguro_, etc.) + **your personal BisTaglish lexicon** automatically harvested from your Training Studio prompts.
   - **Morphological Affix Detector:** Words carrying productive Cebuano/Tagalog affixes (`nag-`, `mag-`, `gi-`, `gina-`, `na-`, `ka-`, `pag-`, `паka-`, `mi-`, `ni-`, `mo-`, `-an`, `-on`, `-hon`, `-in-`, `-um-`, or reduplicated syllables like `basa-basa`, `hinay-hinay`) that are not standard CMUdict English words are tagged `Native` immediately.
   - **Short-Homograph Context Rule:** Ambiguous short tokens shared across Cebuano/Tagalog and English (`man`, `ba`, `pa`, `sa`, `na`, `to`, `ko`, `mo`, `si`, `ni`, `ay`, `at`) are tagged `Native` whenever adjacent to another Cebuano/Tagalog word (e.g., _"mao **man**"_ or _"okay **na** **ba**"_ never treats `man` or `ba` as English).
2. **Gate 2 — Dual Acoustic Agreement:**
   - For unscripted speech, a word is scored/repaired as English **only** if high-confidence ASR output exists in CMUdict **and** its `wav2vec2` phoneme sequence aligns plausibly to that English word (rejecting forced English hallucinations over Cebuano phrases).
3. **Gate 3 — Trouble-Word Whitelist (Live Repair Only):**
   - Experimental Live Repair **only** repairs English words already verified in your personal trouble-word bank/profile—never arbitrary first-time words.

**Error Reporting Rule:** `0%` false flags on Cebuano and Tagalog words is the **goal**. If real testing does not reach `0%`, Clarity reports the exact measured false-flag error rate and leaves all uncertain words unflagged (pass-through).

---

## 9. Personal Voice Model and the "Own Voice" Guarantee

### 9.1 Two-Tier Repair Chain (Fastest & Most Authentic First)

1. **Tier 1 — Personal Pronunciation Bank (100% Your Real Recorded Voice, Local CPU `<50 ms`):**
   - Every time you pronounce a target English word clearly during Training Studio or Practice, Clarity slices and indexes that clean word take into `user-data/<profile>/bank/` tagged with its **median F0 (pitch)**, **LUFS (loudness)**, and **duration**.
   - When repairing that word, Clarity selects your closest-matching real recording (e.g., soft take for soft speech, firm take for firm speech) and applies subtle WSOLA duration & pitch matching. Zero synthetic voice generation, zero robotic vocoder artifacts.
2. **Tier 2 — Colab-Trained Personal Voice Model (Week 4 Stretch, for Words Not Yet in Bank):**
   - Trained exclusively on _your_ clean recordings in Google Colab ([§10.4](#104-google-colab-training-workflow)): lightweight **Kokoro-82M + Your Personal RVC v2 ONNX Timbre Model** (or **NeuTTS Air / Chatterbox-Turbo** conditioned on your reference audio, selected via Week 4 benchmark).
3. **Tier 3 — Mandatory Own-Voice & Prosody Gate:**
   - Every candidate repair is checked by a local speaker-verification embedding model (`3D-Speaker CAM++` / `WeSpeaker` via `sherpa-onnx`) against your enrolled voiceprint **and** checked for F0/loudness continuity. If similarity or prosody continuity falls below threshold, **the repair is discarded and your original audio plays untouched**.

### 9.2 Prosody Matching & Splicing Rules

- Splice boundaries snap to low-energy consonant/pause valleys (`5–15 ms` equal-power crossfade).
- Target loudness matches the surrounding 1-second phrase LUFS; subtle captured room tone is blended under the spliced word so background ambience never drops to "dead digital silence" for half a second.
- If matching your live delivery requires shifting a bank/TTS word by more than `±4 semitones` or stretching duration beyond `0.75×–1.35×`, Clarity aborts the splice to prevent unnatural artifacts.

---

## 10. Training Loop, Readiness, and Google Colab Workflow

### 10.1 Short, Coverage-Driven Recording Sessions

Instead of memorizing acted theatre emotions, Training Studio guides you through **5–8 minute sessions** covering two axes:

1. **Phonetic & Trilingual Content:**
   - English vowels & minimal-pair words (targeting high-value intelligibility contrasts).
   - Everyday meeting/presentation sentences & short paragraphs (Harvard sentences, Rainbow Passage, tech/student standup phrases).
   - **BisTaglish prompts** (natural sentences mixing English with Cebuano and Tagalog—you can edit or add your own everyday phrases) so Clarity learns your real code-switching boundaries.
2. **Acoustic Vocal-Range Cues (Automatic Coverage Grid):**
   - _Quiet / Soft_ (speaking softly as if someone is sleeping nearby — covers "shy/low volume").
   - _Conversational / Everyday_ (normal meeting voice).
   - _Projected / Intense_ (speaking louder, firmer, or higher-pitched/emphatic — covers "angry/urgent/presenting").
   - _Fast vs. Deliberate pace_.
   - Clarity measures actual LUFS, F0, and syllable rate automatically on every take—so even if you don't "act", Clarity knows exactly which parts of your vocal range are covered and which still need samples.

### 10.2 Readiness: When Clarity Stops Asking

Sized realistically so you can hit **"Practice Ready"** in **25–35 minutes of total clean audio** during Weeks 2–3:

| Readiness Dimension                                             | Target Threshold                                                                                                                                  | Why It Matters                                                   |
| --------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| **Core Conversational Audio**                                   | `≥ 15 min` clean validated speech (`SNR ≥ 20 dB`, zero clipping)                                                                                  | Baseline phoneme, voiceprint, and bank calibration               |
| **Quiet / Soft Range Coverage**                                 | `≥ 5 min` below `-28 LUFS`                                                                                                                        | Prevents recognition dropouts when speaking softly/shyly         |
| **Loud / High-Pitch / Intense Coverage**                        | `≥ 5 min` above `-18 LUFS` or `+3 semitones` F0                                                                                                   | Prevents false errors when speaking loudly, urgently, or angrily |
| **BisTaglish Guard Calibration**                                | `≥ 40` mixed English-Cebuano-Tagalog sentences (`0%` native false-flag goal; report actual error rate if unmet & leave uncertain words unflagged) | Verifies Cebuano & Tagalog pass-through on your real phrasing    |
| **English Phoneme Coverage**                                    | All 39 CMUdict phonemes seen `≥ 15×` each                                                                                                         | Ensures no blind spots in Practice scoring                       |
| **Scorer Agreement Check**                                      | `≥ 80%` agreement with you on a 20-word spot-check                                                                                                | Prevents unfair accent penalties                                 |
| **Trouble-Word Bank Coverage** _(for Experimental Live Repair)_ | Top personal trouble words have `≥ 2` clean takes (soft + normal/firm) & pass blind A/B self-test                                                 | Required before a word is eligible for live splicing             |

Once all indicators turn green, Clarity marks your profile **"Ready"** and stops requesting training unless your microphone changes or accuracy drifts.

### 10.3 How Clarity Improves Over Time

- **Every Practice Session (Local CPU, Instant):** Clearest takes automatically upgrade your Pronunciation Bank; phoneme confusion weights and "That sounded fine" overrides update immediately in SQLite.
- **Periodic Cloud Retrain (Google Colab, Optional):** Export new recordings to refresh your RVC timbre model or BisTaglish Whisper LoRA adapter as your dataset grows.

### 10.4 Google Colab Training Workflow

1. Click **Export Colab Bundle** in Clarity → writes a single encrypted/password-zipped archive to `user-data\<profile>\exports\colab_bundle_YYYYMMDD.zip` containing trimmed 16 kHz / 48 kHz clean WAVs and `manifest.json`.
2. Open `training\notebooks\clarity_colab_train.ipynb` in **Google Colab** (Select `Runtime → Change runtime type → T4 GPU`).
3. Upload the zip directly to Colab's ephemeral `/content/` disk (recommended so it never touches Google Drive, or mount Drive temporarily if resuming).
4. Run cells to fine-tune your **Personal RVC v2 ONNX Timbre Model** (and optional **BisTaglish Whisper LoRA**) and export `.onnx` weights.
5. Download `personal_voice_pack.zip` into `models\user\<profile>\` → Clarity imports it, runs the **Own-Voice Gate** verification check, and encrypts the weights at rest via Windows DPAPI.
6. Follow Clarity's **Cloud Cleanup Checklist**: `Runtime → Disconnect and delete runtime` in Colab (wipes `/content/`), and empty Google Drive Trash if Drive was used.

---

## 11. Live Pipeline: Latency, Delay, and Hotkey Safety

### 11.1 Fixed-Delay Design & Laptop Compute Budget

- **Clean Mode (Default):** `D = 0 ms` extra repair buffer. **Stretch target: `≤ 45 ms`**, not a pass/fail gate. Real end-to-end latency (Windows WASAPI capture + DeepFilterNet3 low-latency ~20 ms algorithmic window + Clean DSP + WASAPI render + VB-CABLE internal buffer) is measured directly in Week 1, and a realistic limit is recommended from those measurements.
- **Experimental Live Repair (Hotkey ON):** Constant user-chosen delay `D` (`2.5–5.0 s`). Audio plays continuously at `t - D`. Background inference races to finish before each word hits the playout head; **any repair not ready 50 ms before the word's deadline is silently dropped** so audio never stutters.

| Stage                                          | Primary Model / Method                                          | Est. Compute on i5-1240P (to be measured)                                                    |
| ---------------------------------------------- | --------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Clean DSP + Neural Denoise                     | DeepFilterNet3 LL (`deep_filter_ladspa` v0.5.6, MIT/Apache-2.0) | `< 3 ms` compute per `10 ms` frame (`~20 ms` algorithmic lookahead/STFT latency; `< 8%` CPU) |
| Analysis Pre-Processor + Silero VAD            | C# LUFS/de-clip + Silero VAD v6 ONNX                            | `< 2 ms`                                                                                     |
| Streaming / Chunk ASR                          | Parakeet-TDT 0.6B v2 int8 (`sherpa-onnx`) / `Whisper.net`       | `~0.15–0.45 s`                                                                               |
| Phoneme CTC + Alignment (target English words) | `wav2vec2-xlsr-53-espeak` int8 (CPU or OpenVINO Iris Xe)        | `~0.35–1.10 s`                                                                               |
| Tier 1 Repair (Pronunciation Bank + WSOLA)     | C# WSOLA + F0/LUFS match + Own-Voice Gate                       | `< 60 ms`                                                                                    |
| Tier 2 Repair (Colab Personal TTS/RVC)         | Kokoro-82M + Personal RVC ONNX + Own-Voice Gate                 | `~0.50–1.50 s`                                                                               |

### 11.2 Meeting Safety & Hotkey States

Per your decision, **Live Repair is always OFF when Clarity starts or enters a meeting**:

| State                          | Hotkey (Configurable)         | Mic Delay                                   | Tray / Compact Pill Indicator                                                        |
| ------------------------------ | ----------------------------- | ------------------------------------------- | ------------------------------------------------------------------------------------ |
| **CLEAN (Default)**            | Startup default               | Measured in Week 1 (`45 ms` stretch target) | Green: `CLEAN MIC — Live Repair OFF`                                                 |
| **LIVE REPAIR (Experimental)** | `Ctrl + Alt + R` toggle       | Fixed `D` (`2.5–5.0 s`)                     | Amber: `LIVE REPAIR ON (+3.5s delay)` _(smooth crossfade transition during silence)_ |
| **BYPASS (Raw Mic)**           | `Ctrl + Alt + B` panic toggle | WASAPI + VB-CABLE baseline                  | Gray: `BYPASS — Raw Passthrough`                                                     |

**Monitoring Rule:** Headphone self-monitor (if enabled for voice check) always taps **zero-delay Clean audio**, never the `+D` delayed stream.

---

## 12. Virtual Microphone

- **Month 1 (Must-Have, Week 1): VB-CABLE**
  - `Clarity.AudioHost` outputs processed 48 kHz audio to **`CABLE Input`**.
  - In Windows Sound Settings (_Recording devices → `CABLE Output` → Properties_), we rename the endpoint to **`Clarity Microphone`**.
  - In **Google Meet**: Select `Clarity Microphone` as Microphone, keep your normal headphones/speakers as Output, and turn **off** Meet's built-in noise cancellation so it does not double-compress your cleaned voice.
  - Licensing note: VB-CABLE is free donationware for personal use; if you later publish Clarity publicly, users download VB-CABLE themselves (we do not redistribute its installer).
- **Post-Month-1 (Optional Future Upgrade): Custom Driver**
  - Fork `VirtualDrivers/Virtual-Audio-Driver` (MIT) only if you decide to ship Clarity publicly under a single installer. Kept completely out of the 1-month scope.

---

## 13. Technology Stack & Antigravity IDE Setup

| Layer                  | Technology                                                                                                                                | Why It Fits Your Setup & 1-Month Timeline                                                                                                                                                |
| ---------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **IDE**                | **Antigravity IDE**                                                                                                                       | Already your active IDE. Zero Visual Studio bloat required. Workspace config (`.vscode/settings.json` / tasks inside the project folder) points directly to `tools\dotnet\dotnet.exe`.   |
| **Language & Runtime** | **C# on Portable .NET 10 LTS** (`tools\dotnet\`)                                                                                          | Your main language; LTS supported through Nov 2028; installs 100% inside the project folder via `dotnet-install.ps1`.                                                                    |
| **Desktop UI**         | **WPF** + `CommunityToolkit.Mvvm` + `ScottPlot.WPF`                                                                                       | Fast to build in C#, native Windows 11 styling, zero MSIX packaging friction, smooth real-time level/pitch/waveform meters.                                                              |
| **Audio I/O & DSP**    | **NAudio** (WASAPI event-driven, 48 kHz, 10 ms frames) + custom C# DSP & WSOLA                                                            | Pure C# control over upward compression ("Quiet Lift"), limiting, ring buffers, and glitch-free splicing.                                                                                |
| **Local AI Runtime**   | **ONNX Runtime** (CPU + Intel **OpenVINO EP** for Iris Xe) + **`sherpa-onnx`** + **`Whisper.net`**                                        | Official C# NuGet packages (`org.k2fsa.sherpa.onnx`, `Microsoft.ML.OnnxRuntime`, `Whisper.net`)—all live inference runs natively in C# without needing Python running in the background. |
| **Local Storage**      | **SQLite** (`Microsoft.Data.Sqlite`) + 48 kHz WAV + **Windows DPAPI**                                                                     | Single portable database file in `user-data\`; voiceprints and personal voice models encrypted with your Windows login.                                                                  |
| **Cloud Training Kit** | **Google Colab** (`clarity_colab_train.ipynb`) + local **uv / Python 3.12** (`tools\python\`) only for ONNX export/prep scripts if needed | Keeps heavy PyTorch training on Colab's free T4 GPU and off your laptop.                                                                                                                 |

---

## 14. Models, Libraries, and Datasets: Verified Licenses

Verified on **2026-12-29**. Every external download goes through a **License Gate** script that checks the upstream `LICENSE` / model card and logs exact version, SHA-256 hash, and license into `docs\licenses.md`.

Classes: 🟢 permissive (personal, open-source & commercial OK) · 🟡 copyleft (personal & open-source OK; note for closed-source) · 🔴 non-commercial (excluded from core)

### 14.1 Approved Core Components

| Component                                                                                      | Role in Clarity                                                            | License                  | Class      | Notes                                                                                                                       |
| ---------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------- | ------------------------ | ---------- | --------------------------------------------------------------------------------------------------------------------------- |
| `.NET 10 LTS SDK`, `CommunityToolkit.Mvvm`, `Microsoft.Data.Sqlite`                            | App framework & DB                                                         | MIT                      | 🟢         | Portable install in `tools\dotnet\`                                                                                         |
| `NAudio` & `ScottPlot.WPF`                                                                     | WASAPI audio & waveform/progress charts                                    | MIT                      | 🟢         |                                                                                                                             |
| `ONNX Runtime` + `OpenVINO EP`                                                                 | CPU & Iris Xe iGPU inference                                               | MIT / Apache-2.0         | 🟢         |                                                                                                                             |
| `DeepFilterNet3` (`deep_filter_ladspa` v0.5.6 Windows x64 DLL)                                 | Real-time 48 kHz neural noise suppression (embeds DeepFilterNet3 LL model) | MIT OR Apache-2.0        | 🟢         | Official precompiled Rust/tract Windows DLL; loaded dynamically via C# LADSPA P/Invoke — full quality, no shortcuts         |
| `xUnit` + `xunit.runner.visualstudio` + `Microsoft.NET.Test.Sdk`                               | Automated test framework                                                   | Apache-2.0 / MIT         | 🟢         | Runs real automated verification suites each week                                                                           |
| `sherpa-onnx` (`org.k2fsa.sherpa.onnx`)                                                        | VAD, streaming ASR, speaker embeddings, Kokoro TTS                         | Apache-2.0               | 🟢 / 🟡\*  | \*Only TTS phonemizer touches `espeak-ng` (GPL-3.0); core ASR/VAD/SpeakerID are pure Apache-2.0                             |
| `Silero VAD v6`                                                                                | Voice activity detection                                                   | MIT                      | 🟢         |                                                                                                                             |
| `NVIDIA Parakeet-TDT 0.6B v2` (int8 ONNX)                                                      | Fast local English ASR                                                     | CC-BY-4.0                | 🟢         | Attribution recorded in `docs/licenses.md`                                                                                  |
| `Whisper.net` + `whisper.cpp` + OpenAI Whisper (`base`/`small`)                                | Multilingual / BisTaglish ASR & Colab LoRA base                            | MIT                      | 🟢         |                                                                                                                             |
| `facebook/wav2vec2-xlsr-53-espeak-cv-ft`                                                       | IPA phoneme recognition for CTC alignment & GOP                            | Apache-2.0               | 🟢         | Quantized to int8 ONNX                                                                                                      |
| `CMU Pronouncing Dictionary (CMUdict)`                                                         | English word → phoneme lexicon                                             | BSD-2-Clause style       | 🟢         |                                                                                                                             |
| `stopwords-iso/stopwords-tl` + in-repo Cebuano/Tagalog particle & affix list                   | BisTaglish English-Only Guard                                              | MIT                      | 🟢         | Clean MIT Tagalog stopwords + our own authored Cebuano/Tagalog particle & affix rules (no scraped copyrighted dictionaries) |
| `speechocean762` (OpenSLR SLR101)                                                              | Base GOP pronunciation scorer calibration                                  | CC BY 4.0                | 🟢         | Personalized locally with your feedback                                                                                     |
| `3D-Speaker CAM++` / `WeSpeaker` (via `sherpa-onnx`)                                           | Own-Voice speaker similarity gate                                          | Apache-2.0 / CC-BY-4.0   | 🟢         | Exact checkpoint license verified at download                                                                               |
| `RVC (Retrieval-based-Voice-Conversion)` + `Kokoro-82M` (or `NeuTTS Air` / `Chatterbox-Turbo`) | Week 4 Colab personal voice model candidates                               | MIT / Apache-2.0         | 🟢         | Trained _only_ on your voice                                                                                                |
| Harvard Sentences, Rainbow Passage, custom BisTaglish prompts                                  | Training Studio reading prompts                                            | Public Domain / Own work | 🟢         |                                                                                                                             |
| `VB-CABLE`                                                                                     | Virtual microphone endpoint                                                | Donationware             | (External) | Free for personal use; not bundled in repo                                                                                  |

### 14.2 Deliberately Excluded from Core

| Excluded Item                                                           | Reason Excluded                                                                         | Status                                                                                                                           |
| ----------------------------------------------------------------------- | --------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| `eemberda/phcodeswitch-ceb-dvo` (Cebuano-English Whisper fine-tune)     | Licensed **CC BY-NC 4.0** (non-commercial only)                                         | 🔴 Excluded so Clarity stays publishable; instead you fine-tune MIT `whisper-small` on _your own_ BisTaglish recordings on Colab |
| Coqui XTTS-v2, F5-TTS weights, Fish Speech weights, Meta MMS, L2-ARCTIC | Non-commercial model/dataset licenses                                                   | 🔴 Excluded                                                                                                                      |
| Scraped online Filipino/Cebuano dictionary dumps                        | Underlying website dictionary copyright is often restricted even if scraper code is MIT | 🔴 Excluded; using MIT `stopwords-tl` + clean self-authored grammar particles/affixes + your own prompt vocabulary               |
| Seed-VC, `piper1-gpl`                                                   | GPL-3.0 copyleft (unnecessary given MIT/Apache alternatives)                            | 🟡 Excluded                                                                                                                      |

---

## 15. Laptop Resource Budget (Intel i5-1240P, 16 GB RAM, Iris Xe)

| Mode                                        | RAM Cap    | Sustained CPU Cap                           | Notes for Google Meet Calls                                                                                 |
| ------------------------------------------- | ---------- | ------------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| **Clean Mode (Must-Have)**                  | `≤ 250 MB` | `≤ 8%`                                      | Runs effortlessly alongside Chrome + Google Meet video + screen share                                       |
| **Training Studio & Practice (Must-Haves)** | `≤ 2.2 GB` | Burst `30–60%` for `< 1.5 s` after speaking | Runs offline when not in a heavy video call (or smoothly alongside apps)                                    |
| **Experimental Live Repair (Hotkey ON)**    | `≤ 3.5 GB` | `≤ 45%` sustained                           | Keep laptop plugged into AC power ("Best performance") to prevent 28 W thermal throttling during long calls |

---

## 16. Data, Privacy, and Security

- **100% local by default:** Every recording, SQLite database row, Pronunciation Bank clip, and model lives inside `D:\Antigravity\Voice Project\`.
- **Encrypted voice identity:** Your enrolled speaker voiceprint and personal voice models in `models\user\` are encrypted with Windows **DPAPI** (`ProtectedData` bound to your Windows user account).
- **Enrolled-speaker lock:** Training Studio and Colab bundle export verify that recordings match your enrolled voiceprint so Clarity cannot be used to clone third parties.
- **Git safety:** `.gitignore` blocks `user-data/`, `models/`, `datasets/public/`, `tools/`, `.cache/`, and `.tmp/` from Day 1 so your voice recordings can never be accidentally committed.

---

## 17. Keeping Everything Inside the Project Folder

`tools\env.ps1` sets session-local environment variables so **all** SDKs, NuGet packages, model downloads, and temp files stay strictly inside `D:\Antigravity\Voice Project\`:

- `DOTNET_ROOT` → `D:\Antigravity\Voice Project\tools\dotnet`
- `DOTNET_CLI_HOME` → `D:\Antigravity\Voice Project\.cache\dotnet`
- `NUGET_PACKAGES`, `NUGET_HTTP_CACHE_PATH`, `NUGET_PLUGINS_CACHE_PATH` → `D:\Antigravity\Voice Project\.cache\nuget\...`
- `UV_CACHE_DIR`, `UV_PYTHON_INSTALL_DIR`, `UV_TOOL_DIR`, `HF_HOME` → `D:\Antigravity\Voice Project\.cache\...` and `tools\python`
- `TEMP`, `TMP` (for Clarity build/run sessions) → `D:\Antigravity\Voice Project\.tmp`

### Items Outside the Project Folder (Checked Against Your Machine)

| External Item                             | Status on Your Machine                                                                | Action Needed?                                                                                                                 |
| ----------------------------------------- | ------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------ |
| **Git** & **Visual C++ Runtime**          | Already installed                                                                     | **None**                                                                                                                       |
| **Visual Studio**                         | Not installed                                                                         | **None (not installing)** — Antigravity IDE + portable `.NET 10` in `tools\dotnet\` covers everything                          |
| **VB-CABLE Virtual Audio Driver**         | Not installed yet                                                                     | **Requires your approval in Week 1** before installing into Windows (`C:\Program Files\VB\CABLE` + Windows audio driver store) |
| **Google Colab ephemeral session**        | Cloud browser tab                                                                     | **Week 4 only** (manual upload by you, deleted immediately after training)                                                     |
| _(Optional)_ Antigravity IDE C# extension | Only if you want IDE IntelliSense beyond CLI builds and don't already have it enabled | Would install into Antigravity's user extension dir — **will ask you first if ever needed**                                    |

---

## 18. Folder Structure

```text
D:\Antigravity\Voice Project\
├─ ARCHITECTURE.md                  ← this architecture & 1-month plan
├─ PROGRESS.md                      ← milestone progress, measured results & next steps (chat handoff)
├─ README.md                        ← setup, hotkeys, Google Meet guide
├─ .gitignore                       ← blocks user-data/, models/, tools/, .cache/, .tmp/
├─ docs\
│  ├─ licenses.md                   ← verified license, version & SHA-256 register
│  ├─ weekly-test-log.md            ← Week 1–4 test metrics & benchmark results
│  └─ privacy-and-colab-cleanup.md  ← DPAPI backup & Colab deletion checklist
├─ src\
│  ├─ Clarity.sln
│  ├─ Clarity.Core\                 ← domain models, SQLite, BisTaglish guard, vocal-range math, DPAPI
│  ├─ Clarity.Audio\                ← WASAPI, Clean DSP, Quiet Lift, Limiter, ring buffer, WSOLA splicer
│  ├─ Clarity.Speech\               ← Pre-processor, VAD, ASR, wav2vec2 CTC aligner, scorer, Bank/TTS gate
│  ├─ Clarity.AudioHost\            ← crash-isolated real-time virtual mic process
│  ├─ Clarity.App\                  ← WPF desktop app (Mic, Studio, Practice, Progress, Live Repair hotkey)
│  └─ Clarity.Tests\                ← automated unit, DSP, BisTaglish guard & latency tests
├─ training\
│  ├─ notebooks\
│  │  └─ clarity_colab_train.ipynb  ← self-contained Google Colab T4 training notebook
│  └─ scripts\                      ← model download/quantize & license-gate scripts
├─ models\
│  ├─ base\                         ← Silero VAD, RNNoise/DFN3, Parakeet-TDT, Whisper, wav2vec2, SpeakerID
│  └─ user\<profile>\               ← DPAPI-encrypted voiceprint & Colab personal voice models
├─ datasets\
│  ├─ prompts\                      ← vowels, minimal pairs, English sentences/paragraphs, BisTaglish prompts
│  ├─ lexicons\                     ← CMUdict + Tagalog/Cebuano particle & morphology guard lists
│  └─ public\                       ← speechocean762 calibration reference (optional local cache)
├─ user-data\
│  └─ <profile>\
│     ├─ recordings\<session>\      ← 48 kHz WAV takes (tagged in SQLite with LUFS, F0, rate, prompt)
│     ├─ bank\<word>\               ← clearest personal word takes indexed by pitch/loudness
│     ├─ exports\                   ← encrypted/zipped Colab training bundles
│     └─ clarity.db                 ← SQLite: sessions, takes, phoneme scores, confusion matrix, readiness
├─ tools\                           ← portable .NET 10 SDK, env.ps1 (and portable uv/python if needed)
├─ .cache\                          ← NuGet, dotnet, model caches
└─ .tmp\                            ← session-local temp directory
```

---

## 19. 1-Month Week-by-Week Plan, Testing & De-Scope Options

### 19.1 Week-by-Week Schedule (28 Days)

| Week                                                                                                     | Focus & Milestone Gate                                                                                                                               | Concrete Deliverables                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| -------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Week 1 (Days 1–7)**<br/>**Must-Haves 1 & 2:**<br/>_Foundation + Clarity Mic + Clean Mode_              | Real-time voice cleanup (with real DeepFilterNet3) working as `"Clarity Microphone"` in Google Meet, with measured end-to-end latency                | • **Days 1–2:** Portable `.NET 10 LTS` in `tools\dotnet\`, `env.ps1`, `.gitignore`, 6-project `Clarity.sln`, license gate (`docs\licenses.md`), VB-CABLE install (after your OK) & rename to `"Clarity Microphone"`.<br/>• **Days 3–5:** `Clarity.Audio` + `Clarity.AudioHost`: WASAPI 48 kHz capture → High-Pass → **DeepFilterNet3** (official native LADSPA DLL via C# P/Invoke) → Voice Clarity EQ → **Quiet/Shy Voice Lift** (upward compressor) → **Loud/Angry Peak Limiter** → VB-CABLE output + **End-to-End Latency Measurer** (measures real delay including DeepFilterNet3, Windows WASAPI, and VB-CABLE, and recommends a realistic limit).<br/>• **Days 6–7:** `Clarity.App` Mic Dashboard (input/output selectors, live LUFS/gain-reduction/latency meters, Quiet-to-Confident projection bar, `Ctrl+Alt+B` Bypass hotkey, Named Pipe link to `AudioHost`), self-review, `PROGRESS.md`, and stop for your test & approval.                                                                 |
| **Week 2 (Days 8–14)**<br/>**Must-Have 3:**<br/>_Training Studio & Vocal-Range Recording_                | Record, validate, and index your voice across quiet/normal/loud/high-pitched & BisTaglish prompts                                                    | • **Days 8–9:** SQLite schema (`clarity.db`), DPAPI speaker enrollment (`sherpa-onnx` speaker embedding), prompt packs (vowels, minimal pairs, sentences, paragraphs, editable **English + Cebuano + Tagalog** sentences).<br/>• **Days 10–12:** Recording QA engine (SNR, clipping, truncation, enrolled-speaker check) + automatic **Vocal-Range Analyzer** (tags every take with median F0, LUFS, spectral tilt, syllable rate) + **Acoustic Coverage Readiness Grid**.<br/>• **Days 13–14:** Guided 5-minute session UI, instant waveform/playback review, adaptive prompt picker ("what Clarity still needs to hear"), initial `20–30 min` multi-range voice dataset, self-review, `PROGRESS.md`, and stop for your test & approval.                                                                                                                                                                                                                                                                |
| **Week 3 (Days 15–21)**<br/>**Must-Have 4:**<br/>_Pronunciation Practice, BisTaglish Guard & Confidence_ | Intelligibility-first English practice that understands any vocal delivery and leaves Cebuano & Tagalog unflagged                                    | • **Days 15–16 (Mini Benchmark + ASR/Phoneme Wiring):** Benchmark CPU vs. OpenVINO Iris Xe on _your_ Week 2 recordings; wire **Analysis Pre-Processor** (`-23 LUFS` normalizer) + Silero VAD + `Parakeet-TDT` / `Whisper.net` + `wav2vec2-xlsr-53-espeak` int8 + C# CTC forced aligner.<br/>• **Days 17–18:** **Triple-Gate BisTaglish Guard** (Cebuano/Tagalog lexicon + affix + homograph context rules; `0%` false-flag goal, uncertain words left unflagged, actual error rate reported) + **Intelligibility-First Scorer** (minimal-pair confusion detection + pitch/effort-normalized thresholds + _"That sounded fine"_ calibration button).<br/>• **Days 19–21:** Pronunciation Practice UI (color-coded English words, untouched Cebuano/Tagalog words, phoneme tip cards, side-by-side playback against your clearest **Pronunciation Bank** take, adaptive trouble-word drills, Confidence Progress & Meeting Rehearsal view), self-review, `PROGRESS.md`, and stop for your test & approval. |
| **Week 4 (Days 22–28)**<br/>**Must-Have Verification First, Then Gated Experimental Track**              | **Step 1 (Mandatory):** Test and fix all 4 Must-Haves until all pass.<br/>**Step 2 (Only if all 4 pass):** Colab training & Experimental Live Repair | • **Days 22–24 (Must-Haves First — Non-Negotiable):** Full integrated testing, bug fixing, privacy/crash/glitch audit, and real-world sign-off across all 4 Must-Haves (**Clarity Microphone, Clean Mode, Training Studio, Pronunciation Practice**). **Do not start Colab or Live Repair until all 4 Must-Haves pass.**<br/>• **Days 25–28 (Gated Stretch — Only After All 4 Must-Haves Pass):** `clarity_colab_train.ipynb` + encrypted Colab bundle export/import (delete cloud data afterwards); fixed-delay ring buffer (`D = 2.5–5.0 s`) + deadline WSOLA splicer + **Bank-First Live Repair** (plus optional Colab model fallback) + **Own-Voice & Prosody Gate** behind `Ctrl+Alt+R` (**OFF by default**); final `README.md`, `docs\weekly-test-log.md`, and `PROGRESS.md`.                                                                                                                                                                                                                      |

---

### 19.2 How Each Week's Result Will Be Tested

Every milestone requires **working code, tests actually executed, and measured results** logged in `docs\weekly-test-log.md` and `PROGRESS.md` (explicitly noting anything that failed or was not tested):

| Week       | 1. Automated Tests (`dotnet test`)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           | 2. Laptop Measurements (i5-1240P)                                                                                                                                                                                                                                                                                                                                                                                                                                                              | 3. Real-World Acceptance Test (You + App)                                                                                                                                                                                                                                                                                                                                                                                          |
| ---------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Week 1** | • Ring-buffer wraparound & zero-allocation audio callback test.<br/>• DeepFilterNet3 wrapper test on noisy speech WAV (measured SNR improvement & zero NaN/crash).<br/>• Upward compressor boosts `-36 dBFS` test tone without boosting `-16 dBFS` tone.<br/>• Brickwall limiter caps `+6 dBFS` burst below `-1.0 dBTP` with zero NaN/clipping.<br/>• Folder-isolation audit test (zero files written to `%APPDATA%` or `%USERPROFILE%\.nuget`).                                                                                                                                             | • **End-to-end latency measurement** (mic capture → DeepFilterNet3 → Clean DSP → WASAPI render → VB-CABLE output): `45 ms` is a **stretch target** (not a pass/fail gate); record actual measured ms, break down each stage, and recommend a realistic latency limit.<br/>• Measure sustained CPU & RAM (target `≤ 8%` CPU, `≤ 250 MB` RAM).<br/>• **Crash-isolation test:** Force-kill `Clarity.App.exe` while speaking → `Clarity.AudioHost` keeps streaming Clean audio with zero dropouts. | • **Real Google Meet Test Call (30+ min):** Select `"Clarity Microphone"` in Meet. Speak normally, quietly/shyly, and loudly/emphatically. Confirm clean background, clear volume, zero glitches, acceptable delay, and working `Ctrl+Alt+B` bypass.                                                                                                                                                                               |
| **Week 2** | • QA detector catches synthetic clipped WAVs, low-SNR (`< 12 dB`) WAVs, empty takes, and wrong-speaker takes.<br/>• LUFS & F0 estimator accuracy within `±1.0 LU` / `±3 Hz` on reference speech.<br/>• DPAPI encrypt/decrypt round-trip test + SQLite transaction integrity test.                                                                                                                                                                                                                                                                                                            | • Measure saving, analyzing (SNR + F0 + LUFS + speaker check), and indexing latency for a 10-second recording (target `< 300 ms` on CPU).                                                                                                                                                                                                                                                                                                                                                      | • **Multi-Range Recording Session:** Complete 3 short Studio sessions covering quiet/shy, normal, loud/high-pitched, and BisTaglish prompts. Confirm Readiness Grid accurately updates coverage bars and re-prompts immediately when you clip or mumble off-mic.                                                                                                                                                                   |
| **Week 3** | • **BisTaglish Guard Test:** Feed 100 mixed English + Cebuano + Tagalog utterances. **Goal: `0%` false flags** on Cebuano/Tagalog words (`gyud`, `bitaw`, `karon`, `mao man`, `nag-meeting`, `kasi`, `naman`, etc.). If not `0%`, report the exact measured error rate and assert all uncertain words remain unflagged.<br/>• **Vocal-Range Invariance Test:** Same clear English recording scaled to `-36 LUFS` (quiet) and `-14 LUFS` (loud) produces consistent phoneme GOP scores (`Δ ≤ 8%`).<br/>• Minimal-pair detector test on known substitutions (`/f/→/p/`, `/v/→/b/`, `/θ/→/t/`). | • Measure end-of-utterance Practice feedback latency (target `≤ 1.5 s` for a 5-second sentence on CPU / OpenVINO iGPU) and peak RAM (target `≤ 2.2 GB`).                                                                                                                                                                                                                                                                                                                                       | • **Pronunciation Practice & Calibration Test:** Practice 20 English + BisTaglish prompts in quiet, normal, and loud/high-pitched delivery. Verify: (1) Cebuano & Tagalog words stay unflagged (or exact error rate is logged), (2) intentional English mispronunciations (e.g., _"pan"_ for _"fan"_) are caught, (3) scorer agrees with your judgment `≥ 80%`, and (4) _"That sounded fine"_ suppresses unwanted flags on repeat. |
| **Week 4** | • **First (Mandatory):** Re-run full automated suite for all 4 Must-Haves + fix every open defect until all 4 pass.<br/>• **Second (Only if all 4 Must-Haves pass):**<br/> – **Deadline Drop Test:** Late repair (`+10 ms` past deadline) plays original audio with zero clicks.<br/> – **Own-Voice & Prosody Gate Test:** Wrong speaker or `+8 semitone` mismatch rejected 100%.<br/> – **Default-Off Safety Test:** Startup always initializes `LiveRepairEnabled = false`.                                                                                                                | • **First:** 60-minute stability soak test across all 4 Must-Haves.<br/>• **Second (if Live Repair started):** Measure sustained CPU/RAM and underrun count over 30 minutes alongside an active browser call at fixed delay `D`.                                                                                                                                                                                                                                                               | • **First:** End-to-end Google Meet + Training Studio + Practice sign-off on all 4 Must-Haves.<br/>• **Second (if Live Repair started):** Blind A/B own-voice check (15 shuffled clips) + live call/stream test verifying Meet starts in Clean Mode (`Live Repair OFF`), `Ctrl+Alt+R` toggles cleanly, and zero Cebuano/Tagalog or wrong-word edits occur.                                                                         |

---

### 19.3 Options If We Fall Behind (Never Auto-Cut)

**No target will ever be quietly lowered and no feature will be silently removed.** If any component cannot meet its target within the 1-month timeline, I will stop, show the measured gap, and ask you to pick from concrete options such as:

| Option                                                           | When to Present It                                                                           | Trade-Off Presented for Your Decision                                                                                                                                                                                                                                                                                                                                            |
| ---------------------------------------------------------------- | -------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Already Deferred (Post-Month-1)**                              | Agreed up front                                                                              | Custom kernel audio driver (VB-CABLE used in Month 1), floating Live Coach overlay, and multi-track offline file editor.                                                                                                                                                                                                                                                         |
| **Option A — Bank-Only Experimental Live Repair**                | If all 4 Must-Haves pass in Week 4, but Colab TTS/RVC is too slow or sounds synthetic on CPU | Keep Experimental Live Repair strictly in **Pronunciation-Bank-Only mode** (splicing only your real recorded clear word takes via WSOLA—faster and 100% your real voice).                                                                                                                                                                                                        |
| **Option B — Defer Experimental Live Repair & Colab to Month 2** | If Week 4's mandatory Must-Have testing & bug-fixing uses all of Days 22–28                  | Ship all **4 Must-Haves** rock-solid and fully tested; keep `Ctrl+Alt+R` disabled until Month 2.                                                                                                                                                                                                                                                                                 |
| **Option C — Keep Practice 100% Local (Skip Colab in Month 1)**  | If local ONNX models + SQLite calibration already meet Practice accuracy and time is tight   | Zero cloud round-trip in Month 1; all 4 Must-Haves stay 100% offline.                                                                                                                                                                                                                                                                                                            |
| **Protected Core (Must-Haves)**                                  | Never downgraded or faked                                                                    | 1. **Clarity Microphone** via VB-CABLE in Google Meet<br/>2. **Clean Mode** (DeepFilterNet3, EQ, Quiet/Shy Voice Lift, Peak Limiter, bypass)<br/>3. **Training Studio** (multi-range & BisTaglish recordings + QA + readiness)<br/>4. **Pronunciation Practice** (intelligibility feedback across vocal deliveries, leaving Cebuano & Tagalog unflagged, with drills & progress) |

---

## 20. Quality Bar & Working Agreements

These rules govern every milestone from Week 1 onward:

### Quality Bar

1. **No shortcuts, placeholder code, or fake results** for any must-have.
2. **Real verification every milestone:** working code, tests actually executed, and real measured results recorded in `docs\weekly-test-log.md` and `PROGRESS.md`.
3. **Full transparency:** clearly state what failed, what has known limits, or what was not tested.
4. **No silent compromises:** if something cannot meet its target within 1 month, stop and present options instead of quietly lowering a target or dropping a feature.
5. **Pre-completion self-review:** before declaring any milestone done, explicitly audit the code and runtime for **crashes, audio glitches, privacy leaks, and missed requirements**.

### How We Work

1. **Folder containment:** keep the entire project inside `D:\Antigravity\Voice Project` (VB-CABLE is the planned external exception).
2. **Download & install gate:** before downloading or installing _anything_, list what goes inside and outside the project folder—with versions, sizes, and licenses—and wait for your explicit OK.
3. **Voice identity & live safety:** your voice stays your own; Experimental Live Repair is always **OFF by default** and enabled only via a hotkey.
4. **Milestone stop-and-approve:** stop at the end of every milestone, give you simple step-by-step tests (including a real Google Meet test where applicable), and continue only after you approve.
5. **Session continuity (`PROGRESS.md`):** at the end of every milestone, update `PROGRESS.md` with completed work, measured results, open issues, and exact next steps so a brand-new chat can continue cleanly.
