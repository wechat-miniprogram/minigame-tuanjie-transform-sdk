/* eslint-disable no-param-reassign */
import moduleHelper from '../module-helper';
import { isSupportPlayBackRate } from '../../check-version';
import { audios, localAudioMap, downloadingAudioMap, innerAudioVolume, WEBAudio } from './store';
import { createInnerAudio, destroyInnerAudio } from './utils';
import { IGNORE_ERROR_MSG, INNER_AUDIO_UNDEFINED_MSG } from './const';
import download from './download';

const funs = {
  getFullUrl: download.getFullUrl,
  checkLocalFile: download.checkLocalFile,
  handleDownloadEnd: download.handleDownloadEnd,
  downloadAudios: download.downloadAudios,

  setAudioSrc(audio, getSrc) {
    return new Promise((resolve, reject) => {
      const src = download.getFullUrl(getSrc);
      
      audio.isLoading = src;
      if (download.checkLocalFile(src)) {
        audio.src = localAudioMap[src];
        delete audio.isLoading;
        download.handleDownloadEnd(src, true);
        resolve(localAudioMap[src]);
      }
      else if (audio.needDownload) {
        download
          .downloadAudios(src)
          .then(() => {
            if (audio) {
              audio.src = localAudioMap[src];
              delete audio.isLoading;
              resolve(localAudioMap[src]);
            }
            else {
              console.warn('资源已被删除:', src);
              reject({
                errCode: -1,
                errMsg: '资源已被删除',
              });
            }
          })
          .catch(() => {
            console.warn('资源下载失败:', src);
            if (audio) {
              audio.src = src;
              delete audio.isLoading;
            }
            reject({
              errCode: -1,
              errMsg: '资源下载失败',
            });
          });
      }
      else {
        
        
        audio.src = src;
        delete audio.isLoading;
        resolve(src);
      }
    });
  },
};
function checkHasAudio(id) {
  if (audios[id]) {
    return true;
  }
  console.error(INNER_AUDIO_UNDEFINED_MSG, id);
  return false;
}
export default {
  
  WXCreateInnerAudioContext(src, loop, startTime, autoplay, volume, playbackRate, needDownload) {
    const { audio: getAudio, id } = createInnerAudio();
    getAudio.needDownload = needDownload;
    if (src) {
      
      funs.setAudioSrc(getAudio, src).catch((e) => {
        moduleHelper.send('OnAudioCallback', JSON.stringify({
          callbackId: id,
          errMsg: 'onError',
          result: JSON.stringify(e),
        }));
      });
    }
    if (loop) {
      getAudio.loop = true;
    }
    if (autoplay) {
      getAudio.autoplay = true;
    }
    if (typeof startTime === 'undefined') {
      startTime = 0;
    }
    if (startTime > 0) {
      getAudio.startTime = +startTime.toFixed(2);
    }

    let volumeValue;
    if (typeof volume === 'undefined') {
      volumeValue = 1;
    }
    else {
      volumeValue = +volume.toFixed(2);
    }
    innerAudioVolume.set(getAudio, volumeValue);
    if (WEBAudio.isMute) {
      volumeValue = 0;
    }
    if (volumeValue !== 1) {
      getAudio.volume = volumeValue;
    }

    if (!isSupportPlayBackRate) {
      playbackRate = 1;
    }
    if (typeof playbackRate !== 'undefined' && playbackRate !== 1) {
      getAudio.playbackRate = +playbackRate.toFixed(2);
    }
    return id;
  },

  WXInnerAudioContextSetBool(id, k, v) {
    if (!checkHasAudio(id)) {
      return;
    }
    audios[id][k] = Boolean(+v);
  },

  WXInnerAudioContextSetString(id, k, v) {
    if (!checkHasAudio(id)) {
      return;
    }

    if (k === 'src') {
      funs.setAudioSrc(audios[id], v);
    }
    else if (k === 'needDownload') {
      audios[id].needDownload = !!v;
    }
    else {
      audios[id][k] = v;
    }
  },

  WXInnerAudioContextSetFloat(id, k, v) {
    if (!checkHasAudio(id)) {
      return;
    }
    let value = +v.toFixed(2);
    if (k === 'volume') {
      innerAudioVolume.set(audios[id], value);
      if (WEBAudio.isMute) {
        value = 0;
      }
    }
    audios[id][k] = value;
  },

  WXInnerAudioContextGetFloat(id, k) {
    if (!checkHasAudio(id)) {
      return 0;
    }
    return audios[id][k];
  },

  WXInnerAudioContextGetBool(id, k) {
    if (!checkHasAudio(id)) {
      return false;
    }
    return audios[id][k];
  },
  WXInnerAudioContextPlay(id) {
    if (!checkHasAudio(id)) {
      return;
    }

    const url = audios[id].isLoading;
    if (url) {
      if (downloadingAudioMap[url]) {
        downloadingAudioMap[url].push({
          resolve: () => {
            if (typeof audios[id] !== 'undefined') {
              audios[id].play();
            }
          },
          reject: () => { },
        });
      }
      else {
        audios[id].src = url;
        audios[id].play();
      }
    }
    else {
      audios[id].play();
    }
  },
  WXInnerAudioContextPause(id) {
    if (!checkHasAudio(id)) {
      return;
    }
    audios[id].pause();
  },
  WXInnerAudioContextStop(id) {
    if (!checkHasAudio(id)) {
      return;
    }
    audios[id].stop();
  },
  WXInnerAudioContextDestroy(id) {
    if (!checkHasAudio(id)) {
      return;
    }
    destroyInnerAudio(id, false);
  },
  WXInnerAudioContextSeek(id, position) {
    if (!checkHasAudio(id)) {
      return;
    }
    audios[id].seek(+position.toFixed(3));
  },

  WXInnerAudioContextAddListener(id, key) {
    if (!checkHasAudio(id)) {
      return;
    }
    if (key === 'onCanplay') {
      audios[id][key](() => {

        // @ts-ignore
        // eslint-disable-next-line @typescript-eslint/no-unused-vars
        const { duration, buffered, referrerPolicy, volume } = audios[id];
        setTimeout(() => {
          moduleHelper.send('OnAudioCallback', JSON.stringify({
            callbackId: id,
            errMsg: key,
          }));
        }, 0);
      });
    }
    else if (key === 'onError') {
      audios[id][key]((e) => {
        if (key === 'onError') {
          console.error(e);

          if (e.errMsg && e.errMsg.indexOf(IGNORE_ERROR_MSG) > -1) {
            return;
          }
        }
        moduleHelper.send('OnAudioCallback', JSON.stringify({
          callbackId: id,
          errMsg: key,
          result: JSON.stringify(e),
        }));
      });
    }
    else {
      audios[id][key](() => {
        moduleHelper.send('OnAudioCallback', JSON.stringify({
          callbackId: id,
          errMsg: key,
        }));
      });
    }
  },
  WXInnerAudioContextRemoveListener(id, key) {
    if (!checkHasAudio(id)) {
      return;
    }
    audios[id][key]();
  },
  WXPreDownloadAudios(paths, id) {
    funs
      .downloadAudios(paths)
      .then(() => {
        moduleHelper.send('WXPreDownloadAudiosCallback', JSON.stringify({
          callbackId: id.toString(),
          errMsg: '0',
        }));
      })
      .catch(() => {
        moduleHelper.send('WXPreDownloadAudiosCallback', JSON.stringify({
          callbackId: id.toString(),
          errMsg: '1',
        }));
      });
  },
};
