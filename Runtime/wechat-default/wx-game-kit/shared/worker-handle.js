// @ts-nocheck
/* eslint-disable */
import { WorkerChannel } from './worker-channel';

export class WorkerHandle {
  constructor(worker, path, channelOptions) {
    this.worker = worker;
    this.path = path;
    this.channel = new WorkerChannel(worker, channelOptions || {});
    this.terminated = false;
  }

  isReady() {
    return !this.terminated && this.channel && this.channel.isReady();
  }

  terminate() {
    if (this.terminated) return;
    this.terminated = true;

    if (this.channel && typeof this.channel.terminate === 'function') {
      try { this.channel.terminate(); } catch (e) {
        console.warn('[worker-handle] channel terminate failed:', e && e.message);
      }
    }
    this.channel = null;

    try {
      if (this.worker && typeof this.worker.terminate === 'function') {
        this.worker.terminate();
      }
    } catch (e) {
      console.warn('[worker-handle] terminate failed:', e && e.message);
    }
    this.worker = null;
  }
}
