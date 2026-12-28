// The only clock. Playback speed changes how fast it moves, never what happens at a given second.
export class Player {
  position = 0;
  playing = false;
  speed = 1;

  constructor(run) {
    this.run = run;
    this.duration = run.fixture.durationSeconds;
    run.advanceTo(0);
  }

  get second() { return Math.floor(this.position); }
  get ended() { return this.position >= this.duration; }

  play() { if (!this.ended) this.playing = true; }
  pause() { this.playing = false; }

  tick(milliseconds) {
    if (this.playing) this.#moveTo(this.position + milliseconds * this.speed / 1000);
  }

  /** Pauses and moves to the next sample. */
  step() {
    this.pause();
    const size = this.run.fixture.stepSeconds;
    this.#moveTo((Math.floor(this.position / size) + 1) * size);
  }

  #moveTo(position) {
    this.position = Math.min(this.duration, position);
    this.run.advanceTo(this.position);
    if (this.ended) this.pause();
  }
}
