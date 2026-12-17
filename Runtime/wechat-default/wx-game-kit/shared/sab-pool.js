// @ts-nocheck
/* eslint-disable */
import { createRing, resetCursors } from './sab-ring';

export class SabPool {
  constructor(opts) {
    this.worker = opts.worker;
    this.kind = opts.kind || 'tcp';
    this.sendCap = opts.sendCap || 1024 * 1024;
    this.recvCap = opts.recvCap || 1024 * 1024;
    this.maxIdle = Number.isFinite(opts.maxIdle) ? Math.max(0, Math.floor(opts.maxIdle)) : 3;
    this.ackTimeoutMs = Number.isFinite(opts.ackTimeoutMs) ? Math.max(1, Math.floor(opts.ackTimeoutMs)) : 100;
    this.msgAttach = opts.msgAttach;
    this.msgDetach = opts.msgDetach;

    this.active = new Map();      // socketId -> pair（使用中）
    this.pendingAck = new Map();  // socketId -> { pair, at }（已发 DETACH，等 worker 确认）
    this.idle = [];               // 已 ACK、可安全复用
    this._ackTimer = null;
  }

  acquire(socketId) {
    if (this.active.has(socketId)) return this.active.get(socketId);

    let pair = this.idle.length ? this.idle.shift() : null;
    if (pair) {
      resetCursors(pair.sendRing);
      resetCursors(pair.recvRing);
    } else {
      const sendRing = createRing(this.sendCap);
      const recvRing = createRing(this.recvCap);
      if (!sendRing || !recvRing) {
        console.warn('[sab-pool:' + this.kind + '] createRing failed, SAB unavailable');
        return null;
      }
      pair = { sendRing, recvRing };
    }
    this.active.set(socketId, pair);

    try {
      this.worker.postMessage({
        type: this.msgAttach,
        kind: this.kind,
        socketId,
        sendSab: pair.sendRing.sab,
        recvSab: pair.recvRing.sab,
        sendCap: this.sendCap,
        recvCap: this.recvCap,
      });
    } catch (e) {
      console.error('[sab-pool:' + this.kind + '] attach postMessage failed, socket disabled. socketId=' + socketId + ' err=' + (e && e.message));
      this.active.delete(socketId);
      return null;
    }
    return pair;
  }

  release(socketId) {
    const pair = this.active.get(socketId);
    if (!pair) return;
    this.active.delete(socketId);

    try {
      this.worker.postMessage({ type: this.msgDetach, kind: this.kind, socketId });
    } catch (e) {
      console.warn('[sab-pool:' + this.kind + '] detach postMessage failed. socketId=' + socketId + ' err=' + (e && e.message));
    }

    // 未收到 ACK 前不可复用：worker 可能仍在读写该 SAB。
    this.pendingAck.set(socketId, { pair, at: Date.now() });
    this._scheduleAckCheck();
  }

  expectAck(socketId) {
    const pair = this.active.get(socketId);
    if (!pair) return;
    this.active.delete(socketId);
    this.pendingAck.set(socketId, { pair, at: Date.now() });
    this._scheduleAckCheck();
  }

  onDetachAck(socketId) {
    const entry = this.pendingAck.get(socketId);
    if (!entry) return;
    this.pendingAck.delete(socketId);

    resetCursors(entry.pair.sendRing);
    resetCursors(entry.pair.recvRing);
    if (this.idle.length < this.maxIdle) {
      this.idle.push(entry.pair);
    }
  }

  _scheduleAckCheck() {
    if (this._ackTimer) return;
    this._ackTimer = setTimeout(() => {
      this._ackTimer = null;
      const now = Date.now();
      this.pendingAck.forEach((entry, id) => {
        if (now - entry.at >= this.ackTimeoutMs) {
          this.pendingAck.delete(id);
          console.warn('[sab-pool:' + this.kind + '] detach ack timeout, SAB dropped (not reused). socketId=' + id);
        }
      });
      if (this.pendingAck.size > 0) this._scheduleAckCheck();
    }, this.ackTimeoutMs);
  }

  get(socketId) {
    return this.active.get(socketId) || null;
  }

  activeCount() { return this.active.size; }

  idleCount() { return this.idle.length; }

  pendingAckCount() { return this.pendingAck.size; }
}
