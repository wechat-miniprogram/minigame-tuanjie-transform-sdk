// @ts-nocheck
/* eslint-disable no-undef */

import channel from './shared/worker-channel';

const MSG = {
  INIT_CONFIG: 100,

  AUDIO_CREATE: 110,
  AUDIO_SET_BOOL: 111,
  AUDIO_SET_STRING: 112,
  AUDIO_SET_FLOAT: 113,
  AUDIO_PLAY: 116,
  AUDIO_PAUSE: 117,
  AUDIO_STOP: 118,
  AUDIO_DESTROY: 119,
  AUDIO_SEEK: 120,
  AUDIO_ADD_LISTENER: 121,
  AUDIO_REMOVE_LISTENER: 122,

  AUDIO_SET_MUTE: 150,
  AUDIO_ON_HIDE: 151,
  AUDIO_ON_SHOW: 152,
  AUDIO_INTERRUPTION: 153,

  SOUND_CHANNEL_CREATE: 160,
  SOUND_CHANNEL_DESTROY: 161,
  SOUND_CHANNEL_PLAY: 162,
  SOUND_CHANNEL_STOP: 163,
  SOUND_CHANNEL_PAUSE: 164,
  SOUND_CHANNEL_RESUME: 165,
  SOUND_CHANNEL_SET_VOLUME: 166,
  SOUND_CHANNEL_SET_LOOP: 167,
  SOUND_CHANNEL_SET_PITCH: 168,
  SOUND_CHANNEL_SEEK: 169,

  AUDIO_EVENT: 200,
  AUDIO_SNAPSHOT: 201,
  SOUND_EVENT: 260,
  SOUND_SNAPSHOT: 261,
};

const audios = {};
const metas = {};
const origVol = new WeakMap();
let isMute = false;
let interruptList = {};
let cfg = { assetPrefix: 'Assets', dataFileCDN: '' };

const soundChannels = {};
const soundInterruptList = {};

function pauseAllForInterrupt() {
  if (Object.keys(interruptList).length > 0 || Object.keys(soundInterruptList).length > 0) {
    console.log('[audio-worker] pauseAllForInterrupt in state, return.');
    return;
  }
  interruptList = {};
  Object.keys(soundInterruptList).forEach((k) => delete soundInterruptList[k]);
  Object.keys(audios).forEach((id) => {
    const a = audios[id];
    const m = metas[id];
    // 切后台/被打断时清掉待起播标记：避免回到前台后 onCanplay 把已暂停的音频自动播起来
    if (m) m.pendingPlay = false;
    if (a && a.paused === false) {
      interruptList[id] = true;
      try { a.pause(); } catch (e) {
        console.warn('[audio-worker] interrupt pause failed. audioId=' + id + ' err=' + (e && e.message));
      }
    }
  });
  Object.keys(soundChannels).forEach((channelId) => {
    const slot = soundChannels[channelId];
    if (!slot) return;
    slot.pendingPlay = false;
    if (slot.audio && slot.audio.paused === false) {
      soundInterruptList[channelId] = true;
      try { slot.audio.pause(); } catch (e) {
        console.warn('[audio-worker] sound interrupt pause failed. channelId=' + channelId + ' err=' + (e && e.message));
      }
    }
  });
}

function resumeAllAfterInterrupt() {
  Object.keys(audios).forEach((id) => {
    const a = audios[id];
    if (a && interruptList[id]) {
      try { a.play(); } catch (e) {
        console.warn('[audio-worker] interrupt resume failed. audioId=' + id + ' err=' + (e && e.message));
      }
    }
  });
  interruptList = {};
  Object.keys(soundChannels).forEach((channelId) => {
    const slot = soundChannels[channelId];
    if (slot && slot.audio && soundInterruptList[channelId]) {
      try { slot.audio.play(); } catch (e) {
        console.warn('[audio-worker] sound interrupt resume failed. channelId=' + channelId + ' err=' + (e && e.message));
      }
    }
  });
  Object.keys(soundInterruptList).forEach((k) => delete soundInterruptList[k]);
}

const RETURNABLE_EVENT_KEYS = new Set([
  'onCanplay', 'onPlay', 'onPause', 'onStop', 'onEnded', 'onWaiting',
  'onSeeking', 'onSeeked', 'onError', 'onTimeUpdate',
]);

const IGNORE_ERROR_MSG = "audio is playing, don't play again";

function postEvent(audioId, key, result) {
  try {
    channel.postMessage(MSG.AUDIO_EVENT, result === undefined
      ? { audioId, key }
      : { audioId, key, result });
  } catch (e) {
  }
}

function postSoundEvent(channelId, key, result) {
  try {
    channel.postMessage(MSG.SOUND_EVENT, result === undefined
      ? { channelId, key }
      : { channelId, key, result });
  } catch (e) {
  }
}

const OFF_EVENT_NAMES = ['Play', 'Pause', 'Stop', 'Canplay', 'Error',
  'Ended', 'Waiting', 'Seeking', 'Seeked', 'TimeUpdate'];

function offAllAudioListeners(audio) {
  if (!audio) return;
  for (let i = 0; i < OFF_EVENT_NAMES.length; i++) {
    const off = audio['off' + OFF_EVENT_NAMES[i]];
    if (typeof off === 'function') {
      try { off(); } catch (e) {
        console.warn('[audio-worker] off' + OFF_EVENT_NAMES[i] + '() failed:', e && e.message);
      }
    }
  }
}

function createAudio(audioId) {
  if (audios[audioId]) return audios[audioId];
  if (typeof worker.createInnerAudioContext !== 'function') {
    console.error('[audio-worker] worker.createInnerAudioContext unavailable');
    return null;
  }
  const audio = worker.createInnerAudioContext({ useWebAudioImplement: true });
  audios[audioId] = audio;
  metas[audioId] = {
    pendingPlay: false,
    canplay: false,
    srcSeq: 0,
    listeners: new Set(),
  };

  if (typeof audio.onCanplay === 'function') {
    audio.onCanplay(() => {
      const m = metas[audioId];
      if (!m) return;
      m.canplay = true;
      if (m.pendingPlay) {
        m.pendingPlay = false;
        try { audio.play(); } catch (e) {
          console.error('[audio-worker] onCanplay pending play failed. audioId=' + audioId + ' err=' + (e && e.message));
          postEvent(audioId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
        }
      }

      if (m.listeners.has('onCanplay')) {
        postEvent(audioId, 'onCanplay');
      }
    });
  }

  if (typeof audio.onError === 'function') {
    audio.onError((e) => {
      if (e && e.errMsg && e.errMsg.indexOf(IGNORE_ERROR_MSG) > -1) return;
      const m = metas[audioId];
      if (m && m.listeners.has('onError')) {
        postEvent(audioId, 'onError', e);
      }
    });
  }

  return audio;
}

function destroyAudio(audioId) {
  const audio = audios[audioId];
  if (!audio) return;
  // 先删引用：让 destroy 之前/之后迟到的回调（onCanplay / onError 等）判空退出
  delete audios[audioId];
  delete metas[audioId];
  // 中断恢复列表同步清理
  delete interruptList[audioId];
  // 再 off 全部监听：平台 destroy() 未必清理监听，不 off 会让 InnerAudioContext 实例与
  // 闭包被事件源持续持有而泄漏（与主线程 utils.js 复用分支的显式 off 对齐）
  offAllAudioListeners(audio);
  try { audio.destroy(); } catch (e) {
    console.warn('[audio-worker] audio.destroy() failed. audioId=' + audioId + ' err=' + (e && e.message));
  }
}

function applySrc(audio, audioId, src) {
  if (!src) return;
  audio.src = src;
  const m = metas[audioId];
  if (m) {
    m.canplay = false;
    // 切 src 后旧的 pendingPlay 作废：迟到的 onCanplay 可能属于上一个 src，
    // 继续沿用 pendingPlay 会用错资源起播。业务需重新调用 Play。
    m.pendingPlay = false;
    m.srcSeq = (m.srcSeq || 0) + 1;
  }
}

function bindSoundAudioListeners(channelId, audio) {
  if (typeof audio.onCanplay === 'function') {
    audio.onCanplay(() => {
      const s = soundChannels[channelId];
      if (!s) return;
      s.canplay = true;

      if (s.pendingPlay && !s.playStarted) {
        s.pendingPlay = false;
        try {
          if (s.pendingStartTime > 0) audio.startTime = s.pendingStartTime;
          audio.play();
          s.playStarted = true;
        } catch (e) {
          console.error('[audio-worker] sound onCanplay pending play failed. channelId=' + channelId + ' err=' + (e && e.message));
          postSoundEvent(channelId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
        }
      } else if (s.pendingPlay) {
        s.pendingPlay = false;
      }
    });
  }

  if (typeof audio.onPlay === 'function') {
    audio.onPlay(() => {
      const s = soundChannels[channelId];
      if (!s) return;
      s.isStopped = false;
      s.playStarted = true;
      s.pendingPlay = false;
      if (s.stopTicker) {
        clearTimeout(s.stopTicker);
        s.stopTicker = null;
      }
      if (!s.loop) {
        const duration = audio.duration || 0;
        if (duration > 0) {
          const ms = Math.floor(duration * 1000) + 1000;
          // onEnded 不触发时的兜底：到点强制 stop
          s.stopTicker = setTimeout(() => {
            const cur = soundChannels[channelId];
            if (!cur) return;
            cur.stopTicker = null;
            if (!cur.audio) return;
            try { cur.audio.stop(); } catch (e) {
              console.warn('[audio-worker] sound stop failed. channelId=' + channelId + ' err=' + (e && e.message));
            }
          }, ms);
        }
      }
    });
  }
  if (typeof audio.onPause === 'function') {
    audio.onPause(() => {
      const s = soundChannels[channelId];
      if (!s) return;
      if (s.stopTicker) {
        clearTimeout(s.stopTicker);
        s.stopTicker = null;
      }
    });
  }
  if (typeof audio.onEnded === 'function') {
    audio.onEnded(() => {
      const s = soundChannels[channelId];
      if (s) {
        s.isStopped = true;
        if (s.stopTicker) {
          clearTimeout(s.stopTicker);
          s.stopTicker = null;
        }
        if (s.endedFired) return;
        s.endedFired = true;
      }
      postSoundEvent(channelId, 'onEnded');
      // 播放结束即销毁底层实例
      releaseSoundAudio(channelId, 'ended');
    });
  }
  if (typeof audio.onStop === 'function') {
    audio.onStop(() => {
      const s = soundChannels[channelId];
      if (s) {
        s.isStopped = true;
        if (s.stopTicker) {
          clearTimeout(s.stopTicker);
          s.stopTicker = null;
        }
        if (s.endedFired) return;
        s.endedFired = true;
      }
      postSoundEvent(channelId, 'onEnded');
      // 停止即销毁底层实例
      releaseSoundAudio(channelId, 'stop');
    });
  }
  if (typeof audio.onError === 'function') {
    audio.onError((e) => {
      const errMsg = (e && e.errMsg) || '';
      if (!errMsg || errMsg.indexOf('play audio fail') < 0) return;
      postSoundEvent(channelId, 'onError', e);

      // 起播失败清理
      const s = soundChannels[channelId];
      if (!s) return;
      if (s.stopTicker) {
        clearTimeout(s.stopTicker);
        s.stopTicker = null;
      }
      if (s.playDelayTimer) {
        clearTimeout(s.playDelayTimer);
        s.playDelayTimer = null;
      }
      if (s.stopDelayTimer) {
        clearTimeout(s.stopDelayTimer);
        s.stopDelayTimer = null;
      }
      try { audio.stop(); } catch (err) {
        console.warn('[audio-worker] sound audio.stop() on error failed. channelId=' + channelId + ' err=' + (err && err.message));
      }
      // 平台未触发 onStop 时兜底补发 onEnded 并释放
      if (!s.endedFired) {
        s.endedFired = true;
        postSoundEvent(channelId, 'onEnded');
        releaseSoundAudio(channelId, 'error');
      }
    });
  }
}

function createSoundAudio(channelId) {
  const slot = soundChannels[channelId];
  if (!slot) return null;
  if (typeof worker.createInnerAudioContext !== 'function') {
    console.error('[audio-worker] worker.createInnerAudioContext unavailable for sound channel ' + channelId);
    return null;
  }
  const audio = worker.createInnerAudioContext({ useWebAudioImplement: true });
  slot.audio = audio;
  slot.canplay = false;
  slot.pendingPlay = false;
  slot.playStarted = false;
  bindSoundAudioListeners(channelId, audio);
  return audio;
}

function releaseSoundAudio(channelId, reason) {
  const slot = soundChannels[channelId];
  if (!slot) return;
  const audio = slot.audio;
  slot.audio = null;
  slot.src = '';
  slot.canplay = false;
  slot.pendingPlay = false;
  slot.pendingStartTime = 0;
  slot.playStarted = false;
  slot.isStopped = true;
  if (slot.playDelayTimer) {
    clearTimeout(slot.playDelayTimer);
    slot.playDelayTimer = null;
  }
  if (slot.stopDelayTimer) {
    clearTimeout(slot.stopDelayTimer);
    slot.stopDelayTimer = null;
  }
  if (slot.stopTicker) {
    clearTimeout(slot.stopTicker);
    slot.stopTicker = null;
  }
  delete soundInterruptList[channelId];
  if (!audio) return;
  offAllAudioListeners(audio);
  try { audio.destroy(); } catch (e) {
    console.warn('[audio-worker] sound audio.destroy() failed. channelId=' + channelId
      + ' reason=' + reason + ' err=' + (e && e.message));
  }
  console.log('[audio-worker] sound audio released. channelId=' + channelId + ' reason=' + reason);
}

const Handlers = {
  [MSG.INIT_CONFIG](payload) {
    cfg = Object.assign(cfg, payload || {});
  },

  [MSG.AUDIO_CREATE](payload) {
    const {
      audioId, src, loop, startTime, autoplay, volume,
      playbackRate, needDownload,
    } = payload || {};
    if (!audioId) return;
    const audio = createAudio(audioId);
    if (!audio) return;
    audio.needDownload = !!needDownload;
    if (src) applySrc(audio, audioId, src);
    if (loop) audio.loop = true;
    if (autoplay) audio.autoplay = true;
    if (startTime && startTime > 0) audio.startTime = startTime;

    let vol = (typeof volume === 'undefined') ? 1 : volume;
    origVol.set(audio, vol);
    if (isMute) vol = 0;
    if (vol !== 1) audio.volume = vol;
    if (typeof playbackRate !== 'undefined' && playbackRate !== 1) {
      try { audio.playbackRate = playbackRate; } catch (e) {
        console.warn('[audio-worker] set playbackRate failed. audioId=' + audioId + ' rate=' + playbackRate + ' err=' + (e && e.message));
      }
    }
  },

  [MSG.AUDIO_SET_BOOL](payload) {
    const a = audios[payload && payload.audioId];
    if (!a) return;
    try { a[payload.k] = !!payload.v; } catch (e) {
      console.warn('[audio-worker] set bool failed. audioId=' + payload.audioId + ' k=' + payload.k + ' err=' + (e && e.message));
    }
  },

  [MSG.AUDIO_SET_STRING](payload) {
    const { audioId, k, v } = payload || {};
    const a = audios[audioId];
    if (!a) return;
    if (k === 'src') {
      applySrc(a, audioId, v);
    } else if (k === 'needDownload') {
      a.needDownload = !!v;
    } else {
      try { a[k] = v; } catch (e) {
        console.warn('[audio-worker] set string failed. audioId=' + audioId + ' k=' + k + ' err=' + (e && e.message));
      }
    }
  },

  [MSG.AUDIO_SET_FLOAT](payload) {
    const { audioId, k, v } = payload || {};
    const a = audios[audioId];
    if (!a) return;
    let value = v;
    if (k === 'volume') {
      origVol.set(a, value);
      if (isMute) value = 0;
    }
    try { a[k] = value; } catch (e) {
      console.warn('[audio-worker] set float failed. audioId=' + audioId + ' k=' + k + ' err=' + (e && e.message));
    }
  },

  [MSG.AUDIO_PLAY](payload) {
    const id = payload && payload.audioId;
    const a = audios[id];
    const m = metas[id];
    if (!a || !m) return;
    if (m.canplay) {
      try { a.play(); } catch (e) {
        console.error('[audio-worker] audio.play() failed. audioId=' + id + ' err=' + (e && e.message));
        postEvent(id, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
    } else {
      m.pendingPlay = true;
    }
  },

  [MSG.AUDIO_PAUSE](p) {
    const a = audios[p && p.audioId];
    const m = metas[p && p.audioId];
    // 暂停/停止后清掉待起播标记：否则后续 onCanplay 会把用户已暂停的音频自动播起来
    if (m) m.pendingPlay = false;
    // 用户显式暂停：移出中断恢复列表
    if (p && p.audioId != null) delete interruptList[p.audioId];
    if (a) {
      try { a.pause(); } catch (e) {
        console.warn('[audio-worker] audio.pause() failed. audioId=' + (p && p.audioId) + ' err=' + (e && e.message));
      }
    }
  },
  [MSG.AUDIO_STOP](p) {
    const a = audios[p && p.audioId];
    const m = metas[p && p.audioId];
    if (m) m.pendingPlay = false;
    // 用户显式停止：移出中断恢复列表
    if (p && p.audioId != null) delete interruptList[p.audioId];
    if (a) {
      try { a.stop(); } catch (e) {
        console.warn('[audio-worker] audio.stop() failed. audioId=' + (p && p.audioId) + ' err=' + (e && e.message));
      }
    }
  },
  [MSG.AUDIO_SEEK](p) {
    const a = audios[p && p.audioId];
    if (a) {
      try { a.seek(p.position); } catch (e) {
        console.warn('[audio-worker] audio.seek(' + (p && p.position) + ') failed. audioId=' + (p && p.audioId) + ' err=' + (e && e.message));
      }
    }
  },
  [MSG.AUDIO_DESTROY](p) {
    destroyAudio(p && p.audioId);
  },

  [MSG.AUDIO_ADD_LISTENER](payload) {
    const { audioId, key } = payload || {};
    const a = audios[audioId];
    const m = metas[audioId];
    if (!a || !m) return;
    if (!RETURNABLE_EVENT_KEYS.has(key)) return;
    if (m.listeners.has(key)) return;
    m.listeners.add(key);

    if (key === 'onCanplay' || key === 'onError') return;

    if (typeof a[key] === 'function') {
      a[key](() => {
        postEvent(audioId, key);
      });
    }
  },

  [MSG.AUDIO_REMOVE_LISTENER](payload) {
    const { audioId, key } = payload || {};
    const a = audios[audioId];
    const m = metas[audioId];
    if (!a || !m) return;
    m.listeners.delete(key);
    if (key === 'onCanplay' || key === 'onError') return;
    const offKey = key.replace(/^on/, 'off');
    if (typeof a[offKey] === 'function') {
      try { a[offKey](); } catch (e) {
        console.warn('[audio-worker] audio.' + offKey + '() failed. audioId=' + audioId + ' err=' + (e && e.message));
      }
    }
  },

  [MSG.AUDIO_SET_MUTE](p) {
    const value = !!(p && p.value);
    if (isMute === value) return;
    isMute = value;
    Object.keys(audios).forEach((id) => {
      const a = audios[id];
      const orig = origVol.get(a);
      try { a.volume = value ? 0 : (typeof orig === 'number' ? orig : 1); } catch (e) {
        console.warn('[audio-worker] mute volume toggle failed. audioId=' + id + ' err=' + (e && e.message));
      }
    });
    Object.keys(soundChannels).forEach((channelId) => {
      const slot = soundChannels[channelId];
      if (!slot) return;
      // 实例已释放：保留 slot.volume，重建时应用
      if (!slot.audio) return;
      try { slot.audio.volume = value ? 0 : slot.volume; } catch (e) {
        console.warn('[audio-worker] sound mute volume toggle failed. channelId=' + channelId + ' err=' + (e && e.message));
      }
    });
  },

  [MSG.AUDIO_ON_HIDE]() {
    pauseAllForInterrupt();
  },

  [MSG.AUDIO_ON_SHOW]() {
    resumeAllAfterInterrupt();
  },

  [MSG.AUDIO_INTERRUPTION](p) {
    const phase = p && p.phase;
    if (phase === 'begin') pauseAllForInterrupt();
    else if (phase === 'end') resumeAllAfterInterrupt();
  },

  [MSG.SOUND_CHANNEL_CREATE](payload) {
    const { channelId } = payload || {};
    if (!channelId || soundChannels[channelId]) return;
    // 实例在 PLAY 时创建，ended / stop / destroy 时释放
    const slot = {
      audio: null,
      src: '',
      loop: false,
      volume: 1,
      pitch: 1,
      canplay: false,
      isStopped: true,
      pendingPlay: false,
      pendingStartTime: 0,
      playStarted: false,
      playDelayTimer: null,
      stopDelayTimer: null,
      stopTicker: null,
      endedFired: false,
      srcSeq: 0,
    };
    soundChannels[channelId] = slot;
  },

  [MSG.SOUND_CHANNEL_DESTROY](payload) {
    const { channelId } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    releaseSoundAudio(channelId, 'destroy');
    delete soundChannels[channelId];
    delete soundInterruptList[channelId];
  },

  [MSG.SOUND_CHANNEL_PLAY](payload) {
    const { channelId, soundSrc, offset, delay, volume, loop } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    // 实例可能已释放：重建并重放状态
    let recreated = false;
    let audio = slot.audio;
    if (!audio) {
      // 防御：无 src 不建实例
      if (!soundSrc) {
        console.warn('[audio-worker] sound play without src, skip. channelId=' + channelId);
        return;
      }
      audio = createSoundAudio(channelId);
      if (!audio) return;
      recreated = true;
    }

    // 新的播放应取消尚未触发的延迟 stop，否则它会在播放过程中把声音停掉
    if (slot.stopDelayTimer) {
      clearTimeout(slot.stopDelayTimer);
      slot.stopDelayTimer = null;
    }

    if (soundSrc && (recreated || slot.src !== soundSrc)) {
      slot.src = soundSrc;
      slot.canplay = false;
      // 切 src 后旧的 pendingPlay 作废（迟到的 onCanplay 可能属于上一个 src）
      slot.pendingPlay = false;
      slot.srcSeq = (slot.srcSeq || 0) + 1;
      try { audio.src = soundSrc; } catch (e) {
        console.warn('[audio-worker] sound set src failed. channelId=' + channelId + ' err=' + (e && e.message));
      }
    }

    slot.loop = !!loop;
    try { audio.loop = !!loop; } catch (e) { /* ignore */ }

    if (typeof volume === 'number') {
      slot.volume = volume;
      try { audio.volume = isMute ? 0 : volume; } catch (e) { /* ignore */ }
    }

    // 重建实例需重放 pitch（SET_PITCH 只写 slot 状态）
    if (recreated && typeof slot.pitch === 'number') {
      try { audio.playbackRate = slot.pitch; } catch (e) { /* ignore */ }
    }

    const startTime = (typeof offset === 'number' && offset > 0) ? offset : 0;

    const doPlay = () => {
      slot.playDelayTimer = null;
      if (!soundChannels[channelId]) return;
      // 延迟起播期间实例可能已释放：重建并重放状态
      audio = slot.audio;
      if (!audio) {
        // 防御：无 src 不建实例
        if (!soundSrc) {
          console.warn('[audio-worker] sound deferred play without src, skip. channelId=' + channelId);
          return;
        }
        audio = createSoundAudio(channelId);
        if (!audio) return;
        slot.src = soundSrc;
        slot.canplay = false;
        slot.pendingPlay = false;
        slot.srcSeq = (slot.srcSeq || 0) + 1;
        try { audio.src = soundSrc; } catch (e) { /* ignore */ }
        try {
          audio.loop = !!slot.loop;
          audio.volume = isMute ? 0 : slot.volume;
          if (typeof slot.pitch === 'number') audio.playbackRate = slot.pitch;
        } catch (e) { /* ignore */ }
      }
      const wasPlaying = !!slot.playStarted && !slot.isStopped;
      slot.endedFired = false;
      slot.playStarted = false;
      if (slot.canplay) {
        try {
          if (startTime > 0 && wasPlaying) {
            audio.seek(startTime);
            slot.playStarted = true;
            // seek 不会触发 onPlay：非 loop 的 stopTicker 需按剩余时长重设，否则会提前 stop
            if (slot.stopTicker) {
              clearTimeout(slot.stopTicker);
              slot.stopTicker = null;
            }
            if (!slot.loop) {
              const duration = audio.duration || 0;
              const remain = duration - startTime;
              if (remain > 0) {
                slot.stopTicker = setTimeout(() => {
                  const cur = soundChannels[channelId];
                  if (!cur) return;
                  cur.stopTicker = null;
                  if (!cur.audio) return;
                  try { cur.audio.stop(); } catch (e) {
                    console.warn('[audio-worker] sound stop failed. channelId=' + channelId + ' err=' + (e && e.message));
                  }
                }, Math.floor(remain * 1000) + 1000);
              }
            }
            console.log('[audio-worker] sound seek on playing channel. channelId=' + channelId + ' position=' + startTime);
          } else {
            if (startTime > 0) audio.startTime = startTime;
            audio.play();
            slot.playStarted = true;
          }
        } catch (e) {
          console.error('[audio-worker] sound audio.play() failed. channelId=' + channelId + ' err=' + (e && e.message));
          postSoundEvent(channelId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
        }
      } else {
        slot.pendingPlay = true;
        slot.pendingStartTime = startTime;
        try {
          if (startTime > 0) audio.startTime = startTime;
          audio.play();
          slot.playStarted = true;
        } catch (e) {
        }
      }
    };

    if (slot.playDelayTimer) {
      clearTimeout(slot.playDelayTimer);
      slot.playDelayTimer = null;
    }
    const delayMs = (typeof delay === 'number' && delay > 0) ? delay * 1000 : 0;
    if (delayMs > 4) {
      slot.playDelayTimer = setTimeout(doPlay, delayMs);
    } else {
      doPlay();
    }
  },

  [MSG.SOUND_CHANNEL_STOP](payload) {
    const { channelId, delay } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    // 用户显式停止：移出中断恢复列表
    delete soundInterruptList[channelId];
    if (slot.playDelayTimer) {
      clearTimeout(slot.playDelayTimer);
      slot.playDelayTimer = null;
    }
    // 覆盖上一次尚未触发的延迟 stop，避免它在新的播放过程中把声音停掉
    if (slot.stopDelayTimer) {
      clearTimeout(slot.stopDelayTimer);
      slot.stopDelayTimer = null;
    }
    slot.pendingPlay = false;
    const doStop = () => {
      slot.stopDelayTimer = null;
      if (!soundChannels[channelId]) return;
      slot.isStopped = true;
      // 实例已释放：无需再停
      if (!slot.audio) return;
      try { slot.audio.stop(); } catch (e) {
        console.warn('[audio-worker] sound audio.stop() failed. channelId=' + channelId + ' err=' + (e && e.message));
      }
    };
    const delayMs = (typeof delay === 'number' && delay > 0) ? delay * 1000 : 0;
    if (delayMs > 4) {
      slot.stopDelayTimer = setTimeout(doStop, delayMs);
    } else {
      doStop();
    }
  },

  [MSG.SOUND_CHANNEL_PAUSE](payload) {
    const slot = soundChannels[payload && payload.channelId];
    if (!slot) return;
    slot.pendingPlay = false;
    // 用户显式暂停：移出中断恢复列表
    if (payload && payload.channelId != null) delete soundInterruptList[payload.channelId];
    if (slot.stopDelayTimer) {
      clearTimeout(slot.stopDelayTimer);
      slot.stopDelayTimer = null;
    }
    // 实例已释放：只保留 slot 状态
    if (!slot.audio) return;
    try { slot.audio.pause(); } catch (e) {
      console.warn('[audio-worker] sound audio.pause() failed. err=' + (e && e.message));
    }
  },

  [MSG.SOUND_CHANNEL_RESUME](payload) {
    const slot = soundChannels[payload && payload.channelId];
    if (!slot) return;
    if (slot.stopDelayTimer) {
      clearTimeout(slot.stopDelayTimer);
      slot.stopDelayTimer = null;
    }
    if (!slot.audio) return;
    try { slot.audio.play(); } catch (e) {
      console.warn('[audio-worker] sound audio.play() (resume) failed. err=' + (e && e.message));
    }
  },

  [MSG.SOUND_CHANNEL_SET_VOLUME](payload) {
    const { channelId, v } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    slot.volume = v;
    if (!slot.audio) return;
    try { slot.audio.volume = isMute ? 0 : v; } catch (e) {
      console.warn('[audio-worker] sound set volume failed. channelId=' + channelId + ' err=' + (e && e.message));
    }
  },

  [MSG.SOUND_CHANNEL_SET_LOOP](payload) {
    const { channelId, loop } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    slot.loop = !!loop;
    if (!slot.audio) return;
    try { slot.audio.loop = !!loop; } catch (e) {
      console.warn('[audio-worker] sound set loop failed. channelId=' + channelId + ' err=' + (e && e.message));
    }
  },

  [MSG.SOUND_CHANNEL_SET_PITCH](payload) {
    const { channelId, v } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    slot.pitch = v;
    if (!slot.audio) return;
    try { slot.audio.playbackRate = v; } catch (e) {
      console.warn('[audio-worker] sound set pitch failed. channelId=' + channelId + ' err=' + (e && e.message));
    }
  },

  [MSG.SOUND_CHANNEL_SEEK](payload) {
    const { channelId, position } = payload || {};
    const slot = soundChannels[channelId];
    if (!slot) return;
    if (!slot.audio) return;
    try { slot.audio.seek(position); } catch (e) {
      console.warn('[audio-worker] sound audio.seek() failed. channelId=' + channelId + ' err=' + (e && e.message));
    }
  },
};

function dispatch(cmd) {
  if (!cmd || typeof cmd.type !== 'number') return;
  const fn = Handlers[cmd.type];
  if (fn) fn(cmd.payload);
}

// 快照推送频率按状态自适应：
//   有音频在播        → 16ms（保证 currentTime 平滑）
//   有实例但全部暂停  → 100ms
//   无任何实例        → 200ms
const SNAPSHOT_INTERVAL_MS = 16;
const SNAPSHOT_PAUSED_INTERVAL_MS = 100;
const SNAPSHOT_IDLE_INTERVAL_MS = 200;

function pushSnapshots() {
  let anyPlaying = false;

  const audioIds = Object.keys(audios);
  if (audioIds.length > 0) {
    const snapshots = [];
    for (let i = 0; i < audioIds.length; i++) {
      const id = audioIds[i];
      const a = audios[id];
      if (!a) continue;
      const paused = a.paused !== false;
      if (!paused) anyPlaying = true;
      snapshots.push({
        id,
        currentTime: a.currentTime || 0,
        duration: a.duration || 0,
        paused,
        buffered: a.buffered || 0,
        volume: a.volume,
        loop: !!a.loop,
        autoplay: !!a.autoplay,
        // 必须带上 needDownload：主线程 stateCache 是整体替换，缺失会被冲掉，
        // 导致 resolveSrcForWorker 误判为"无需下载"而跳过本地缓存/预下载。
        needDownload: !!a.needDownload,
      });
    }
    if (snapshots.length > 0) {
      try {
        channel.postMessage(MSG.AUDIO_SNAPSHOT, { snapshots });
      } catch (e) {
        console.warn('[audio-worker] snapshot postMessage failed:', e && e.message);
      }
    }
  }

  const channelIds = Object.keys(soundChannels);
  if (channelIds.length > 0) {
    const soundSnapshots = [];
    for (let i = 0; i < channelIds.length; i++) {
      const cid = channelIds[i];
      const slot = soundChannels[cid];
      if (!slot) continue;
      const a = slot.audio;
      // 实例已释放：推送已停止快照，保证快照链不断
      if (!a) {
        soundSnapshots.push({
          channelId: cid,
          currentTime: 0,
          duration: 0,
          paused: true,
          isStopped: true,
        });
        continue;
      }
      const paused = a.paused !== false;
      if (!paused && !slot.isStopped) anyPlaying = true;
      soundSnapshots.push({
        channelId: cid,
        currentTime: a.currentTime || 0,
        duration: a.duration || 0,
        paused,
        isStopped: !!slot.isStopped,
      });
    }
    if (soundSnapshots.length > 0) {
      try {
        channel.postMessage(MSG.SOUND_SNAPSHOT, { snapshots: soundSnapshots });
      } catch (e) {
        console.warn('[audio-worker] sound snapshot postMessage failed:', e && e.message);
      }
    }
  }

  const hasAny = audioIds.length > 0 || channelIds.length > 0;
  const delay = anyPlaying
    ? SNAPSHOT_INTERVAL_MS
    : (hasAny ? SNAPSHOT_PAUSED_INTERVAL_MS : SNAPSHOT_IDLE_INTERVAL_MS);
  setTimeout(pushSnapshots, delay);
}
pushSnapshots();

channel.init((cmd) => {
  if (!cmd) return;
  if (cmd.type === 'INIT_PAYLOAD' && cmd.payload) {
    const ip = cmd.payload;
    if (ip.config) {
      cfg = Object.assign(cfg, ip.config);
    }
    return;
  }
  dispatch(cmd);
});
