
/* eslint-disable no-param-reassign */
import { isPc, isAndroid, isSupportPlayBackRate, isSupportInnerAudio } from '../../check-version';
import { WEBAudio, unityAudioVolume } from './store';
import { TEMP_DIR_PATH } from './const';
import { printErrMsg } from './utils';
import { heapBufferSlice } from '../utils';
import workerManager from './audio-worker-manager';
import clipCache from './sound-clip-cache';
import { encodePCMToWAV } from './pcm-to-wav';

const MSG = workerManager.MSG;
const defaultSoundLength = 441000;
const clipPendingChannels = new Map();

function flushPendingPlay(clipId) {
  const chans = clipPendingChannels.get(clipId);
  if (!chans || !chans.length) return;
  clipPendingChannels.delete(clipId);

  const meta = clipCache.get(clipId);
  const url = meta ? meta.url : '';
  if (!url || !meta.ready) return;

  chans.forEach((channel) => {
    const pending = channel.__pendingPlay;
    if (!pending || !channel.__channelId) return;
    channel.__pendingPlay = null;
    channel.__clipId = clipId;

    let vol = unityAudioVolume.get(channel);
    if (typeof vol !== 'number') vol = channel.volume;

    workerManager.postQueued(MSG.SOUND_CHANNEL_PLAY, {
      channelId: channel.__channelId,
      soundSrc: url,
      offset: pending.offset || 0,
      delay: pending.delay || 0,
      volume: vol,
      loop: !!pending.loop,
    });
  });
}



function clearPendingPlay(channel) {
  if (!channel) return;
  channel.__pendingPlay = null;
  if (clipPendingChannels.size === 0) return;
  clipPendingChannels.forEach((chans, clipId) => {
    const idx = chans.indexOf(channel);
    if (idx >= 0) {
      chans.splice(idx, 1);
      if (!chans.length) clipPendingChannels.delete(clipId);
    }
  });
}

class AudioChannelInstanceWorker {
  constructor(callback, userData) {
    this.callback = callback;
    this.userData = userData;
    this.loop = false;
    this.volume = 1;
    this.pitch = 1;
    this.__clipId = 0;
    this.__channelId = 0;
    this.__pendingPlay = null;
    this.__threeD = false;
    this.__loopStart = 0;
    this.__loopEnd = 0;
  }

  release() {
    clearPendingPlay(this);
    if (this.__channelId) {
      const cid = this.__channelId;
      this.__channelId = 0; 
      workerManager.unregisterSoundChannelCallbacks(cid);
      workerManager.postQueued(MSG.SOUND_CHANNEL_DESTROY, { channelId: cid });
    }
  }

  resetGain() { }

  isStopped() {
    const snap = workerManager.getSoundChannelSnapshot(this.__channelId);
    if (!snap) return true;
    return !!snap.isStopped;
  }

  getPosition() {
    const snap = workerManager.getSoundChannelSnapshot(this.__channelId);
    if (!snap) return 0;
    return snap.currentTime || 0;
  }
}

const pendingClipWrites = new Map();

function audioFingerprint(audioData) {
  const len = audioData.byteLength;
  const u8 = new Uint8Array(audioData);
  const FNV_PRIME = 0x01000193;
  let h = 0x811c9dc5;

  h = Math.imul(h ^ (len >>> 24), FNV_PRIME) >>> 0;
  h = Math.imul(h ^ ((len >>> 16) & 0xff), FNV_PRIME) >>> 0;
  h = Math.imul(h ^ ((len >>> 8) & 0xff), FNV_PRIME) >>> 0;
  h = Math.imul(h ^ (len & 0xff), FNV_PRIME) >>> 0;

  const SAMPLE = 4096;
  if (len <= SAMPLE * 3) {
    for (let i = 0; i < len; i++) {
      h = Math.imul(h ^ u8[i], FNV_PRIME) >>> 0;
    }
  } else {
    const midStart = (len - SAMPLE) >> 1;
    for (let i = 0; i < SAMPLE; i++) {
      h = Math.imul(h ^ u8[i], FNV_PRIME) >>> 0;
    }
    const midEnd = midStart + SAMPLE;
    for (let i = midStart; i < midEnd; i++) {
      h = Math.imul(h ^ u8[i], FNV_PRIME) >>> 0;
    }
    for (let i = len - SAMPLE; i < len; i++) {
      h = Math.imul(h ^ u8[i], FNV_PRIME) >>> 0;
    }
  }
  return h.toString(16).padStart(8, '0');
}

const CLIP_WRITE_MAX_RETRY = 1;
function writeClipFile(tempFilePath, audioData, attempt) {
  const tryCount = typeof attempt === 'number' ? attempt : 0;
  return WXGameKit.fs.writeFile(tempFilePath, audioData)
    .then((res) => {
      const registered = WXGameKit.fs.getCachePath(tempFilePath);
      if (!registered) {
        throw new Error('clip not registered in plugin fs after write: ' + tempFilePath);
      }
      return (typeof res === 'string' && res) || registered;
    })
    .catch((e) => {
      if (tryCount >= CLIP_WRITE_MAX_RETRY) throw e;
      console.warn('[unity-audio-worker] clip write failed, clear plugin file info and retry once. path='
        + tempFilePath + ' err=' + (e && (e.errMsg || e.message)));
      try {
        WXGameKit.fs.removeFileInfo(tempFilePath);
      } catch (err) {  }
      return writeClipFile(tempFilePath, audioData, tryCount + 1);
    });
}

function resolveClipSrc(audioData, clipId, onReady, ext) {
  const fingerprint = audioFingerprint(audioData);
  const tempFilePath = `${TEMP_DIR_PATH}/audio-${audioData.byteLength}-${fingerprint}.${ext || 'mp3'}`;

  
  
  const cachedPath = WXGameKit.fs.getCachePath(tempFilePath);
  if (cachedPath) {
    return { url: cachedPath, ready: true };
  }

  const waiters = pendingClipWrites.get(tempFilePath);
  if (waiters) {
    if (typeof onReady === 'function') waiters.push(onReady);
    return { url: tempFilePath, ready: false };
  }

  const list = [];
  if (typeof onReady === 'function') list.push(onReady);
  pendingClipWrites.set(tempFilePath, list);

  writeClipFile(tempFilePath, audioData)
    .then((realPath) => {
      pendingClipWrites.delete(tempFilePath);
      list.forEach((cb) => {
        try { cb(realPath, null); } catch (e) { printErrMsg(e); }
      });
    })
    .catch((e) => {
      pendingClipWrites.delete(tempFilePath);
      printErrMsg(e);
      list.forEach((cb) => {
        try { cb(null, e); } catch (err) { printErrMsg(err); }
      });
    });

  return { url: tempFilePath, ready: false };
}

const PROBE_TIMEOUT_MS = 5000;
const PROBE_MAX_RETRY = 1;




function probeDurationAsync(clipId, url, attempt) {
  if (!clipCache.has(clipId)) return;
  const tryCount = typeof attempt === 'number' ? attempt : 0;
  let probe = null;
  let timer = null;
  let finished = false;

  const finish = (patch) => {
    if (finished) return;
    finished = true;
    if (timer) {
      clearTimeout(timer);
      timer = null;
    }
    if (patch) clipCache.update(clipId, patch);
    if (probe) {
      try { probe.destroy(); } catch (e) { printErrMsg(e); }
      probe = null;
    }
  };

  try {
    probe = wx.createInnerAudioContext();
    probe.src = url;
    probe.onCanplay(() => {
      const d = probe ? probe.duration : 0;
      finish(d && d > 0 ? { duration: d, length: Math.floor(d * 44100) } : null);
    });
    probe.onError(() => {
      finish(null);
      if (tryCount < PROBE_MAX_RETRY) {
        probeDurationAsync(clipId, url, tryCount + 1);
      }
    });
    timer = setTimeout(() => { finish(null); }, PROBE_TIMEOUT_MS);
  } catch (e) {
    printErrMsg(e);
  }
}

function createClipInstance(audioData, size, overrideMeta, ext) {
  const clipId = ++WEBAudio.audioInstanceIdCounter;
  const header = clipCache.parseAudioHeader(audioData);
  const srcInfo = resolveClipSrc(audioData, clipId, (realPath, err) => {
    if (err || !realPath) {
      const m = clipCache.get(clipId);
      if (m) {
        m.error = true;
        m.ready = false;
        
        m.url = '';
      }
      // 作废该 clip 上排队的待起播，避免频道一直挂着 __pendingPlay
      const chans = clipPendingChannels.get(clipId);
      if (chans) {
        chans.forEach((ch) => { ch.__pendingPlay = null; });
        clipPendingChannels.delete(clipId);
      }
      return;
    }
    const patch = { url: realPath, ready: true };
    if (!clipCache.get(clipId)?.length && header.lengthSamples) {
      patch.length = header.lengthSamples;
    }
    clipCache.update(clipId, patch);

    flushPendingPlay(clipId);

    if (!clipCache.get(clipId)?.length) {
      probeDurationAsync(clipId, realPath);
    }
  }, ext);

  const meta = {
    url: srcInfo.url,
    length: header.lengthSamples || 0,
    channels: header.channels || 0,
    sampleRate: header.sampleRate || 0,
    duration: header.durationSec || 0,
    ready: !!srcInfo.ready,
    error: false,
  };
  if (overrideMeta) Object.assign(meta, overrideMeta);
  clipCache.set(clipId, meta);
  WEBAudio.audioBufferLength += size;

  if (srcInfo.ready && !meta.length) {
    probeDurationAsync(clipId, srcInfo.url);
  }

  WEBAudio.audioInstances[clipId] = {
    __clipId: clipId,
    __size: size,
    error: false,
    get url() { return clipCache.get(clipId)?.url || ''; },
    get length() { return clipCache.get(clipId)?.length || 0; },
    release() {
      clipPendingChannels.delete(clipId);
      clipCache.delete(clipId);
      WEBAudio.audioBufferLength -= size;
    },
    resetGain() { },
    getLength() {
      const m = clipCache.get(clipId);
      return (m && m.length) || 0;
    },
    // eslint-disable-next-line no-unused-vars
    getData(dataPtr, dataLength) {
      console.warn('[unity-audio-worker] _JS_Sound_GetData not supported in audio worker mode');
      return 0;
    },
    getNumberOfChannels() {
      const m = clipCache.get(clipId);
      return (m && m.channels) || 0;
    },
    getFrequency() {
      const m = clipCache.get(clipId);
      return (m && m.sampleRate) || 0;
    },
  };
  return clipId;
}

export default {
  _JS_Sound_Init() {
    WEBAudio.audioWebSupport = 1;
    WEBAudio.audioWebEnabled = 1;
    WEBAudio.audio3DSupport = 0;

    console.log('[unity-audio-worker] init done, backend=InnerAudio');
  },

  _JS_Sound_Create_Channel(callback, userData) {
    const channel = new AudioChannelInstanceWorker(callback, userData);
    const channelId = ++WEBAudio.audioInstanceIdCounter;
    channel.__channelId = channelId;
    WEBAudio.audioInstances[channelId] = channel;

    workerManager.registerSoundChannelCallbacks(channelId, {
      onEnded: () => {
        if (channel.callback && GameGlobal.WXGameKit?.gameInstance?.Module?.dynCall_vi) {
          try {
            GameGlobal.WXGameKit.gameInstance.Module.dynCall_vi(channel.callback, [channel.userData]);
          } catch (e) {
            console.warn('[unity-audio-worker] onEnded dynCall_vi failed:', e && e.message);
          }
        }
      },
      onError: (e) => {
        printErrMsg(e);
      },
    });

    workerManager.postQueued(MSG.SOUND_CHANNEL_CREATE, { channelId });
    return channelId;
  },

  _JS_Sound_Load(ptr, length, decompress) {
    const audioData = heapBufferSlice(GameGlobal.WXGameKit.gameInstance.Module.HEAPU8, ptr, length);

    if (length > 131072) {
      decompress = 0;
    } else {
      decompress = 1;
    }
    if (isPc) decompress = 1;
    if (isAndroid && !isSupportInnerAudio) decompress = 1;
    void decompress;

    return createClipInstance(audioData, length);
  },

  _JS_Sound_Load_PCM(channels, length, sampleRate, ptr) {
    try {
      const heapF32 = GameGlobal.WXGameKit.gameInstance.Module.HEAPF32;
      const wavBuffer = encodePCMToWAV(heapF32, channels, length, sampleRate, ptr);
      if (!wavBuffer) {
        console.warn('[unity-audio-worker] encodePCMToWAV failed, skip clip.');
        return 0;
      }

      const normalizedLength = sampleRate > 0
        ? Math.floor(length * (44100 / sampleRate))
        : length;

      return createClipInstance(wavBuffer, wavBuffer.byteLength, {
        channels,
        sampleRate,
        length: normalizedLength,
        duration: sampleRate > 0 ? length / sampleRate : 0,
      }, 'wav');
    } catch (e) {
      console.error('[unity-audio-worker] _JS_Sound_Load_PCM failed:', e && e.message);
      return 0;
    }
  },

  _JS_Sound_Play(bufferInstance, channelInstance, offset, delay) {
    const clip = WEBAudio.audioInstances[bufferInstance];
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!clip || !channel || !channel.__channelId) {
      console.log('[unity-audio-worker] Trying to play sound which is not loaded.');
      return;
    }
    const meta = clipCache.get(bufferInstance);
    
    if (meta && meta.error) {
      console.warn('[unity-audio-worker] clip write failed, skip play. clipId=' + bufferInstance);
      return;
    }
    const url = meta ? meta.url : '';
    if (!url) {
      console.log('[unity-audio-worker] clip url empty, skip play.');
      return;
    }
    if (!meta.ready) {
      channel.__pendingPlay = {
        offset: typeof offset === 'number' ? offset : 0,
        delay: typeof delay === 'number' ? delay : 0,
        loop: channel.loop,
      };

      let chans = clipPendingChannels.get(bufferInstance);
      if (!chans) {
        chans = [];
        clipPendingChannels.set(bufferInstance, chans);
      }
      if (chans.indexOf(channel) < 0) chans.push(channel);
      console.log('[unity-audio-worker] clip not ready yet, play queued. clipId=' + bufferInstance);
      return;
    }
    channel.__clipId = bufferInstance;

    let vol = unityAudioVolume.get(channel);
    if (typeof vol !== 'number') vol = channel.volume;

    workerManager.postQueued(MSG.SOUND_CHANNEL_PLAY, {
      channelId: channel.__channelId,
      soundSrc: url,
      offset: typeof offset === 'number' ? offset : 0,
      delay: typeof delay === 'number' ? delay : 0,
      volume: vol,
      loop: channel.loop,
    });
  },

  _JS_Sound_Stop(channelInstance, delay) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!channel || !channel.__channelId) return;
    
    clearPendingPlay(channel);
    workerManager.postQueued(MSG.SOUND_CHANNEL_STOP, {
      channelId: channel.__channelId,
      delay: typeof delay === 'number' ? delay : 0,
    });
  },

  _JS_Sound_SetPaused(channelInstance, paused) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!channel || !channel.__channelId) return;
    
    if (paused) clearPendingPlay(channel);
    workerManager.postQueued(
      paused ? MSG.SOUND_CHANNEL_PAUSE : MSG.SOUND_CHANNEL_RESUME,
      { channelId: channel.__channelId },
    );
  },

  _JS_Sound_SetVolume(channelInstance, v) {
    try {
      const volume = Number(v.toFixed(2));
      const channel = WEBAudio.audioInstances[channelInstance];
      if (!channel || !channel.__channelId) return;
      const cur = unityAudioVolume.get(channel);
      if (cur === volume) return;
      unityAudioVolume.set(channel, volume);
      channel.volume = volume;
      workerManager.postQueued(MSG.SOUND_CHANNEL_SET_VOLUME, {
        channelId: channel.__channelId,
        v: volume,
      });
    } catch (e) {
      printErrMsg(`Invalid audio volume ${v} specified to InnerAudio backend!`);
    }
  },

  _JS_Sound_SetLoop(channelInstance, loop) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!channel || !channel.__channelId) return;
    channel.loop = loop > 0;
    workerManager.postQueued(MSG.SOUND_CHANNEL_SET_LOOP, {
      channelId: channel.__channelId,
      loop: channel.loop,
    });
  },

  _JS_Sound_SetPitch(channelInstance, v) {
    try {
      if (!isSupportPlayBackRate) return;
      const channel = WEBAudio.audioInstances[channelInstance];
      if (!channel || !channel.__channelId) return;
      channel.pitch = v;
      workerManager.postQueued(MSG.SOUND_CHANNEL_SET_PITCH, {
        channelId: channel.__channelId,
        v,
      });
    } catch (e) {
      printErrMsg(`Invalid audio pitch ${v} specified to InnerAudio backend!`);
    }
  },

  _JS_Sound_IsStopped(channelInstance) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!channel || !channel.__channelId) return true;
    return channel.isStopped();
  },

  _JS_Sound_GetPosition(channelInstance) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (!channel || !channel.__channelId) return 0;
    return channel.getPosition();
  },

  _JS_Sound_GetLength(bufferInstance) {
    const meta = clipCache.get(bufferInstance);
    if (!meta) return defaultSoundLength;
    return meta.length || defaultSoundLength;
  },

  _JS_Sound_GetLoadState(bufferInstance) {
    const meta = clipCache.get(bufferInstance);
    if (!meta || meta.error) return 2;        
    if (meta.ready) return 0;                 
    return 1;                                 
  },

  _JS_Sound_GetData(bufferInstance, ptr, length) {
    void bufferInstance; void ptr; void length;
    console.warn('[unity-audio-worker] _JS_Sound_GetData not supported in audio worker mode');
    return 0;
  },

  _JS_Sound_GetMetaData(buffer, bufferInstance, metaData) {
    const meta = clipCache.get(bufferInstance);
    if (!meta) {
      buffer[metaData >> 2] = 0;
      buffer[(metaData >> 2) + 1] = 0;
      return false;
    }
    buffer[metaData >> 2] = meta.channels || 0;
    buffer[(metaData >> 2) + 1] = meta.sampleRate || 0;
    return true;
  },

  _JS_Sound_GetAudioBufferSampleRate(soundInstance) {
    const meta = clipCache.get(soundInstance);
    if (!meta || !meta.sampleRate) return WEBAudio.FAKEMOD_SAMPLERATE;
    return meta.sampleRate;
  },

  _JS_Sound_GetAudioContextSampleRate() {
    return WEBAudio.FAKEMOD_SAMPLERATE;
  },

  _JS_Sound_ReleaseInstance(instance) {
    const object = WEBAudio.audioInstances[instance];
    if (object && typeof object.release === 'function') {
      object.release();
    }
    delete WEBAudio.audioInstances[instance];
  },

  _JS_Sound_ResumeIfNeeded() {
  },

  // eslint-disable-next-line no-unused-vars
  _JS_Sound_Set3D(channelInstance, threeD) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (channel) channel.__threeD = !!threeD;
  },

  // eslint-disable-next-line no-unused-vars
  _JS_Sound_SetListenerPosition(x, y, z) { },
  // eslint-disable-next-line no-unused-vars
  _JS_Sound_SetListenerOrientation(x, y, z, xUp, yUp, zUp) { },
  // eslint-disable-next-line no-unused-vars
  _JS_Sound_SetPosition(channelInstance, x, y, z) { },

  _JS_Sound_SetLoopPoints(channelInstance, loopStart, loopEnd) {
    const channel = WEBAudio.audioInstances[channelInstance];
    if (channel) {
      channel.__loopStart = loopStart;
      channel.__loopEnd = loopEnd;
    }
  },
};
