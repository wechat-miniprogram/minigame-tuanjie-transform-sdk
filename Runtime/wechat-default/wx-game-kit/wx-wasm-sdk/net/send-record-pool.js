/* eslint-disable @typescript-eslint/naming-convention */
const INITIAL_SIZE = 512;
const GROW_EXTRA = 256;

const pools = Object.create(null);

function borrow(socketId, needLen) {
  let pool = pools[socketId];
  if (!pool) {
    const cap = Math.max(INITIAL_SIZE, (needLen + GROW_EXTRA) | 0);
    const buffer = new ArrayBuffer(cap);
    pool = { buffer, u8: new Uint8Array(buffer) };
    pools[socketId] = pool;
  } else if (needLen > pool.buffer.byteLength) {
    const cap = needLen + GROW_EXTRA;
    pool.buffer = new ArrayBuffer(cap);
    pool.u8 = new Uint8Array(pool.buffer);
  }
  return pool.u8;
}

function release(socketId) {
  delete pools[socketId];
}

export default {
  borrow,
  release,
};
