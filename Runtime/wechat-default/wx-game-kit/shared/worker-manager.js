// @ts-nocheck
/* eslint-disable */
import { WorkerHandle } from './worker-handle';

class WorkerManagerImpl {
  constructor() {
    this.handles = new Map();
  }

  create(path, options) {
    if (!path) return null;
    if (this.handles.has(path)) return this.handles.get(path);

    const opts = options || {};
    let worker = null;
    try {
      worker = wx.createWorker(path, {
        useExperimentalWorker: opts.useExperimentalWorker !== false,
      });
    } catch (e) {
      console.warn('[worker-manager] wx.createWorker failed for ' + path + ':', e && e.message);
      return null;
    }
    if (!worker) {
      console.warn('[worker-manager] wx.createWorker returned null for ' + path);
      return null;
    }

    const handle = new WorkerHandle(worker, path, {
      bufferSize: opts.bufferSize,
      initPayload: opts.initPayload,
      name: path,
    });
    this.handles.set(path, handle);
    return handle;
  }

  get(path) {
    return this.handles.get(path) || null;
  }

  destroy(path) {
    const handle = this.handles.get(path);
    if (!handle) return;
    handle.terminate();
    this.handles.delete(path);
  }

  getAll() {
    return Array.from(this.handles.values());
  }
}

const workerManager = new WorkerManagerImpl();
export default workerManager;
