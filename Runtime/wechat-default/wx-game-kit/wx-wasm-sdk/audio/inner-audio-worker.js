

import workerManager from './audio-worker-manager';
import moduleHelper from '../module-helper';
import { uid } from '../utils';
import download from './download';

const MSG = workerManager.MSG;

function defaultFloat(k) {
  if (k === 'volume') return 1;
  return 0;
}
function defaultBool() {
  return false;
}

const srcDispatchSeq = new Map(); 
const srcDispatchInFlight = new Map(); 
const pendingPlayIds = new Set(); 

function cancelPendingPlay(audioId, reason) {
  if (pendingPlayIds.delete(audioId)) {
    console.log('[inner-audio-worker] pending play cancelled. audioId=' + audioId + ' reason=' + reason);
  }
}

function flushPendingPlay(audioId, reason) {
  if (!pendingPlayIds.has(audioId)) return;
  
  if (srcDispatchInFlight.has(audioId)) return;

  pendingPlayIds.delete(audioId);

  if (!workerManager.stateCache[audioId]) {
    console.warn('[inner-audio-worker] pending play dropped, instance already released. audioId=' + audioId);
    return;
  }

  
  workerManager.postQueued(MSG.AUDIO_PLAY, { audioId });
  console.log('[inner-audio-worker] pending play flushed after src dispatched. audioId=' + audioId + ' reason=' + reason);
}

function deferPlay(audioId) {
  pendingPlayIds.add(audioId);
  console.log('[inner-audio-worker] play deferred until src dispatched. audioId=' + audioId);
}

function dispatchSrcToWorker(audioId, rawSrc, needDownload) {
  if (!rawSrc) return;
  const seq = (srcDispatchSeq.get(audioId) || 0) + 1;
  srcDispatchSeq.set(audioId, seq);
  srcDispatchInFlight.set(audioId, seq);
  const fullSrc = download.getFullUrl(rawSrc);

  const settle = (value) => {
    if (srcDispatchInFlight.get(audioId) === seq) {
      srcDispatchInFlight.delete(audioId);
    }
    
    if (srcDispatchSeq.get(audioId) !== seq) return;
    if (!workerManager.stateCache[audioId]) {
      cancelPendingPlay(audioId, 'released');
      return;
    }
    workerManager.postQueued(MSG.AUDIO_SET_STRING, {
      audioId,
      k: 'src',
      v: value,
    });
    flushPendingPlay(audioId, 'src-dispatched');
  };

  download.resolveSrcForWorker(fullSrc, needDownload)
    .then((localPath) => {
      settle(localPath || fullSrc);
    })
    .catch((e) => {
      console.warn('[inner-audio-worker] resolveSrcForWorker exception:', e);
      settle(fullSrc);
    });
}

export default {
  WXCreateInnerAudioContext(src, loop, startTime, autoplay, volume, playbackRate, needDownload) {
    const audioId = uid();
    workerManager.stateCache[audioId] = {
      id: audioId,
      currentTime: 0,
      duration: 0,
      paused: true,
      buffered: 0,
      volume: typeof volume === 'undefined' ? 1 : +volume.toFixed(2),
      loop: !!loop,
      autoplay: !!autoplay,
      needDownload: !!needDownload,
    };

    workerManager.postQueued(MSG.AUDIO_CREATE, {
      audioId,
      loop: !!loop,
      startTime: typeof startTime === 'undefined' ? 0 : +startTime.toFixed(2),
      autoplay: !!autoplay,
      volume: typeof volume === 'undefined' ? 1 : +volume.toFixed(2),
      playbackRate: typeof playbackRate === 'undefined' ? 1 : +playbackRate.toFixed(2),
      needDownload: !!needDownload,
    });

    if (src) {
      dispatchSrcToWorker(audioId, src, !!needDownload);
    }

    return audioId;
  },

  WXInnerAudioContextSetBool(id, k, v) {
    const cache = workerManager.stateCache[id];
    if (cache) cache[k] = Boolean(+v);
    workerManager.postQueued(MSG.AUDIO_SET_BOOL, { audioId: id, k, v: !!(+v) });
  },

  WXInnerAudioContextSetString(id, k, v) {
    if (k === 'src') {
      const cache = workerManager.stateCache[id];
      const needDownload = cache ? !!cache.needDownload : true;
      dispatchSrcToWorker(id, v, needDownload);
    } else if (k === 'needDownload') {
      const cache = workerManager.stateCache[id];
      if (cache) cache.needDownload = !!v;
      workerManager.postQueued(MSG.AUDIO_SET_STRING, { audioId: id, k, v });
    } else {
      workerManager.postQueued(MSG.AUDIO_SET_STRING, { audioId: id, k, v });
    }
  },

  WXInnerAudioContextSetFloat(id, k, v) {
    const value = +v.toFixed(2);
    const cache = workerManager.stateCache[id];
    if (cache) cache[k] = value;
    workerManager.postQueued(MSG.AUDIO_SET_FLOAT, { audioId: id, k, v: value });
  },

  WXInnerAudioContextGetFloat(id, k) {
    const cache = workerManager.stateCache[id];
    if (!cache) return defaultFloat(k);
    const v = cache[k];
    return typeof v === 'number' ? v : defaultFloat(k);
  },

  WXInnerAudioContextGetBool(id, k) {
    const cache = workerManager.stateCache[id];
    if (!cache) return defaultBool();
    return !!cache[k];
  },

  WXInnerAudioContextPlay(id) {
    
    if (srcDispatchInFlight.has(id)) {
      deferPlay(id);
      return;
    }
    workerManager.postQueued(MSG.AUDIO_PLAY, { audioId: id });
  },

  WXInnerAudioContextPause(id) {
    cancelPendingPlay(id, 'pause'); 
    workerManager.postQueued(MSG.AUDIO_PAUSE, { audioId: id });
  },

  WXInnerAudioContextStop(id) {
    cancelPendingPlay(id, 'stop'); 
    workerManager.postQueued(MSG.AUDIO_STOP, { audioId: id });
  },

  WXInnerAudioContextDestroy(id) {
    cancelPendingPlay(id, 'destroy');
    workerManager.postQueued(MSG.AUDIO_DESTROY, { audioId: id });
    delete workerManager.stateCache[id];
    srcDispatchSeq.delete(id); 
    srcDispatchInFlight.delete(id);
  },

  WXInnerAudioContextSeek(id, position) {
    const p = +position.toFixed(3);
    workerManager.postQueued(MSG.AUDIO_SEEK, { audioId: id, position: p });
  },

  WXInnerAudioContextAddListener(id, key) {
    workerManager.postQueued(MSG.AUDIO_ADD_LISTENER, { audioId: id, key });
  },

  WXInnerAudioContextRemoveListener(id, key) {
    workerManager.postQueued(MSG.AUDIO_REMOVE_LISTENER, { audioId: id, key });
  },

    WXPreDownloadAudios(paths, id) {
    download.downloadAudios(paths)
      .then(() => {
        moduleHelper.send('WXPreDownloadAudiosCallback', JSON.stringify({
          callbackId: String(id),
          errMsg: '0',
        }));
      })
      .catch(() => {
        moduleHelper.send('WXPreDownloadAudiosCallback', JSON.stringify({
          callbackId: String(id),
          errMsg: '1',
        }));
      });
  },
};
