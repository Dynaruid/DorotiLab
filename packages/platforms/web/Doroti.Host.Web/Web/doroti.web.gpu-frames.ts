/** Frames the GPU holds at once before the next one waits. */
const framesInFlight = 2;
/** Frames in flight while the oldest of them is still young. */
const lateFramesInFlight = 3;
/** The display intervals the frame clock's callbacks are told apart by: 240 Hz to 30 Hz. */
const shortestIntervalMs = 1000 / 240, longestIntervalMs = 1000 / 30;

/**
 * Bounds the frames a WebGPU device holds at once.
 *
 * The browser reports a frame complete about a display interval after the GPU finished it:
 * 10 ms on a 165 Hz display, which asks for a frame every 6 ms. With two frames in flight
 * nearly every frame then waited for a report, and the frame built meanwhile replaced it. So a
 * third frame is taken while the oldest in flight is younger than two display intervals. A
 * frame older than that means the GPU is behind, and it still gets no more than two.
 */
export class WebGpuFrameQueue {
  /** Reports not yet received, oldest first, with when each frame was submitted. */
  private readonly pending = new Map<Promise<void>, number>();
  /** When the frame clock last ran, and the times between the last of its callbacks. */
  private lastDisplayFrame: number | undefined;
  private readonly displayGaps: number[] = [];
  /** The display's interval as those times tell it, 60 Hz until they do. */
  private displayInterval = 1000 / 60;
  private submittedFrames = 0;
  private completedSubmissions = 0;
  private peakInFlight = 0;
  private capacityWaits = 0;
  private capacityWaitMs = 0;
  private maxCapacityWaitMs = 0;
  private completionMs = 0;
  private maxCompletionMs = 0;

  constructor(private readonly now: () => number = () => performance.now()) { }

  /** The frame clock calls this on each display frame it runs on, with that frame's time. */
  displayFrame(timestamp: number): void {
    const gap = this.lastDisplayFrame === undefined ? 0 : timestamp - this.lastDisplayFrame;
    this.lastDisplayFrame = timestamp;
    // A clock that rested between two animations tells nothing about the display.
    if (gap <= 0 || gap >= 4 * longestIntervalMs) return;
    // The middle one of the last few: a callback that came late shortens the next.
    if (this.displayGaps.push(gap) > 9) this.displayGaps.shift();
    const middle = [...this.displayGaps].sort((a, b) => a - b)[this.displayGaps.length >> 1];
    this.displayInterval = Math.min(longestIntervalMs, Math.max(shortestIntervalMs, middle));
  }

  /** Whether the GPU may be given another frame beside the ones it holds. */
  get hasRoom(): boolean {
    if (this.pending.size < framesInFlight) return true;
    if (this.pending.size >= lateFramesInFlight) return false;
    // A frame this young has likely left the GPU already: only the report of it is late.
    const [oldest] = this.pending.values();
    return this.now() - oldest < 2 * this.displayInterval;
  }

  async waitForCapacity(): Promise<void> {
    if (this.hasRoom) return;
    const started = this.now();
    do await Promise.race(this.pending.keys()); while (!this.hasRoom);
    const waited = this.now() - started;
    this.capacityWaits++;
    this.capacityWaitMs += waited;
    this.maxCapacityWaitMs = Math.max(this.maxCapacityWaitMs, waited);
  }

  /** Takes a frame the GPU was just given. `reported` settles when the browser reports it complete. */
  submitted(reported: Promise<unknown>): void {
    const started = this.now();
    this.submittedFrames++;
    const completion: Promise<void> = reported.then(() => {
      this.completedSubmissions++;
      const taken = this.now() - started;
      this.completionMs += taken;
      this.maxCompletionMs = Math.max(this.maxCompletionMs, taken);
    }, () => { }).finally(() => this.pending.delete(completion));
    this.pending.set(completion, started);
    this.peakInFlight = Math.max(this.peakInFlight, this.pending.size);
  }

  /** Settles when every frame submitted so far is reported. */
  async drain(): Promise<void> { await Promise.allSettled([...this.pending.keys()]); }

  /**
   * Since the device was opened: frames that waited for room and for how long, and how long
   * the browser took to report each submitted frame complete.
   */
  diagnostics() {
    return { inFlight: this.pending.size, peakInFlight: this.peakInFlight,
      submittedFrames: this.submittedFrames, completedSubmissions: this.completedSubmissions,
      displayIntervalMs: this.displayInterval, capacityWaits: this.capacityWaits,
      capacityWaitMs: this.capacityWaitMs, maxCapacityWaitMs: this.maxCapacityWaitMs,
      completionMs: this.completionMs, maxCompletionMs: this.maxCompletionMs };
  }
}
