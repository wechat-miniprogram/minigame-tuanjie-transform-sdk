
import moduleHelper from '../module-helper';
import workerManager from '../../shared/worker-manager';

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

const WORKER_PATH = 'workers/audio-worker.js';

let handle = null;
let initAttempted = false;

const stateCache = {};

const soundChannelCache = {};

const soundChannelCallbacks = {};

const UNKNOWN_ID_LOG_INTERVAL_MS = 5000;
let lastUnknownAudioLogAt = 0;
let lastUnknownChannelLogAt = 0;
let unknownAudioCount = 0;
let unknownChannelCount = 0;

function logUnknownId(kind, id) {
  const now = Date.now();
  if (kind === 'audio') {
    unknownAudioCount++;
    if (now - lastUnknownAudioLogAt < UNKNOWN_ID_LOG_INTERVAL_MS) return;
    lastUnknownAudioLogAt = now;
    console.warn('[audio-worker-manager] unknown audioId in snapshot/event (released or protocol error). id='
      + id + ' count=' + unknownAudioCount);
    return;
  }
  unknownChannelCount++;
  if (now - lastUnknownChannelLogAt < UNKNOWN_ID_LOG_INTERVAL_MS) return;
  lastUnknownChannelLogAt = now;
  console.warn('[audio-worker-manager] unknown channelId in snapshot (released or protocol error). channelId='
    + id + ' count=' + unknownChannelCount);
}

function getSnapshot(audioId) {
  return stateCache[audioId];
}

function getSoundChannelSnapshot(channelId) {
  return soundChannelCache[channelId];
}

function registerSoundChannelCallbacks(channelId, callbacks) {
  soundChannelCallbacks[channelId] = callbacks || {};
}

function unregisterSoundChannelCallbacks(channelId) {
  delete soundChannelCallbacks[channelId];
  delete soundChannelCache[channelId];
}

function handleWorkerEvent(payload) {
  if (!payload) return;
  const { audioId, key, result } = payload;
  
  if (!stateCache[audioId]) {
    logUnknownId('audio', audioId);
    return;
  }
  const msg = {
    callbackId: audioId,
    errMsg: key,
  };
  if (result !== undefined) {
    msg.result = typeof result === 'string' ? result : JSON.stringify(result);
  }
  moduleHelper.send('OnAudioCallback', JSON.stringify(msg));
}

function handleSnapshot(payload) {
  const snapshots = payload && payload.snapshots;
  if (!snapshots || !snapshots.length) return;
  for (let i = 0; i < snapshots.length; i++) {
    const s = snapshots[i];
    if (!s || s.id === undefined || s.id === null) continue;
    const prev = stateCache[s.id];
    
    if (!prev) {
      logUnknownId('audio', s.id);
      continue;
    }
    
    
    if (s.needDownload === undefined && prev.needDownload !== undefined) {
      s.needDownload = prev.needDownload;
    }
    stateCache[s.id] = s;
  }
}

function handleSoundSnapshot(payload) {
  const snapshots = payload && payload.snapshots;
  if (!snapshots || !snapshots.length) return;
  for (let i = 0; i < snapshots.length; i++) {
    const s = snapshots[i];
    if (!s || s.channelId === undefined || s.channelId === null) continue;
    
    if (!soundChannelCallbacks[s.channelId]) {
      logUnknownId('channel', s.channelId);
      continue;
    }
    soundChannelCache[s.channelId] = s;
  }
}

function handleSoundEvent(payload) {
  if (!payload) return;
  const { channelId, key, result } = payload;
  const cbs = soundChannelCallbacks[channelId];
  if (!cbs) return;
  const fn = cbs[key];
  if (typeof fn === 'function') {
    try { fn(result); } catch (e) {
      console.warn('[audio-worker-manager] sound callback failed. channelId=' + channelId + ' key=' + key + ' err=' + (e && e.message));
    }
  }
}

function onChannelMessage(type, payload) {
  switch (type) {
    case MSG.AUDIO_EVENT:
      handleWorkerEvent(payload);
      break;
    case MSG.AUDIO_SNAPSHOT:
      handleSnapshot(payload);
      break;
    case MSG.SOUND_EVENT:
      handleSoundEvent(payload);
      break;
    case MSG.SOUND_SNAPSHOT:
      handleSoundSnapshot(payload);
      break;
    default:
      break;
  }
}


function disableAudioWorkerSwitch() {
  try {
    if (typeof WXGameKit === 'undefined' || !WXGameKit.multithreadConfig) return;
    const audio = WXGameKit.multithreadConfig.audio;
    if (audio) audio.enabled = false;
  } catch (e) {
    console.warn('[audio-worker-manager] disableAudioWorkerSwitch failed:', e && e.message);
  }
}

function ensureHandle() {
  if (handle) return handle;
  if (initAttempted) return null;
  initAttempted = true;

  const dataFileCDN = (typeof WXGameKit !== 'undefined' && WXGameKit.config && WXGameKit.config.network && WXGameKit.config.network.dataFileCDN) || '';
  const assetPrefix = (typeof WXGameKit !== 'undefined' && WXGameKit.config && WXGameKit.config.fs && WXGameKit.config.fs.assetPrefix) || 'Assets';

  handle = workerManager.create(WORKER_PATH, {
    useExperimentalWorker: true,
    bufferSize: 256 * 1024,
    initPayload: {
      module: 'audio',
      config: { dataFileCDN, assetPrefix },
    },
  });

  if (!handle) {
    disableAudioWorkerSwitch();
    console.error('[audio-worker-manager] worker handle not created, audio worker disabled (fallback to main thread)');
    return null;
  }

  handle.channel.onMessage(onChannelMessage);

  handle.channel.postQueued(MSG.INIT_CONFIG, { dataFileCDN, assetPrefix });

  try {
    wx.onHide(() => { postLifecycle(MSG.AUDIO_ON_HIDE, {}); });
    wx.onShow(() => { postLifecycle(MSG.AUDIO_ON_SHOW, {}); });
    wx.onAudioInterruptionBegin(() => { postLifecycle(MSG.AUDIO_INTERRUPTION, { phase: 'begin' }); });
    wx.onAudioInterruptionEnd(() => { postLifecycle(MSG.AUDIO_INTERRUPTION, { phase: 'end' }); });
  } catch (e) {
    console.warn('[audio-worker-manager] wx.on * api failed', e);
  }

  console.log('[audio-worker-manager] audio worker lazy-initialized');
  return handle;
}

function postQueued(type, payload) {
  const h = ensureHandle();
  if (!h || !h.isReady()) return false;
  h.channel.postQueued(type, payload);
  return true;
}

function postLifecycle(type, payload) {
  if (handle && handle.isReady()) {
    try {
      handle.channel.postQueued(type, payload);
      handle.channel.flush();
      return true;
    } catch (e) {
      console.warn('[audio-worker-manager] flush before lifecycle failed', e && e.message);
    }
  }
  handle.channel.postMessage(type, payload);
  return true;
}

function flush() {
  if (handle && handle.isReady()) handle.channel.flush();
}

export default {
  MSG,
  isReady() { return !!(handle && handle.isReady()); },
  postQueued,
  flush,
  getSnapshot,
  stateCache,
  getSoundChannelSnapshot,
  soundChannelCache,
  registerSoundChannelCallbacks,
  unregisterSoundChannelCallbacks,
};
