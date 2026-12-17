
import { localAudioMap, downloadingAudioMap } from './store';
import { printErrMsg } from './utils';

export function getFullUrl(v) {
  if (!v) return v;
  if (/^https?:\/\//.test(v) || /^wxfile:\/\//.test(v)) return v;
  const dataFileCDN = (typeof WXGameKit !== 'undefined' && WXGameKit.config && WXGameKit.config.network && WXGameKit.config.network.dataFileCDN) || '';
  const assetPrefix = (typeof WXGameKit !== 'undefined' && WXGameKit.config && WXGameKit.config.fs && WXGameKit.config.fs.assetPrefix) || 'Assets';
  const cdnPath = `${dataFileCDN.replace(/\/$/, '')}/${assetPrefix.replace(/\/$/, '')}`;
  return `${cdnPath.replace(/\/$/, '')}/${v.replace(/^\//, '').replace(/^Assets\//, '')}`;
}

export function handleDownloadEnd(src, succeeded) {
  if (!downloadingAudioMap[src]) return;
  while (downloadingAudioMap[src] && downloadingAudioMap[src].length > 0) {
    const item = downloadingAudioMap[src].shift();
    if (!succeeded) {
      item?.reject();
    } else {
      item?.resolve('');
    }
  }
  delete downloadingAudioMap[src];
}

export function checkLocalFile(src) {
  if (localAudioMap[src]) return true;
  try {
    const path = (typeof WXGameKit !== 'undefined' && WXGameKit.fs && typeof WXGameKit.fs.getCachePath === 'function')
      ? WXGameKit.fs.getCachePath(src)
      : null;
    if (path) {
      localAudioMap[src] = path;
      return true;
    }
  } catch (e) {  }
  return false;
}

export function downloadAudios(paths) {
  const list = String(paths || '').split(',');
  return Promise.all(list.map((v) => {
    const src = getFullUrl(v);
    return new Promise((resolve, reject) => {
      if (!downloadingAudioMap[src]) {
        downloadingAudioMap[src] = [{ resolve, reject }];

        if (checkLocalFile(src)) {
          handleDownloadEnd(src, true);
        } else if (!WXGameKit.fs.getIsAssetCacheable(src)) {
          wx.downloadFile({
            url: src,
            success(res) {
              if (res.statusCode === 200 && res.tempFilePath) {
                localAudioMap[src] = res.tempFilePath;
                handleDownloadEnd(src, true);
              } else {
                handleDownloadEnd(src, false);
              }
            },
            fail(e) {
              handleDownloadEnd(src, false);
              printErrMsg(e);
            },
          });
        } else {
          const xmlhttp = new WXGameKit.network.XMLHttpRequest();
          xmlhttp.open('GET', src, true);
          xmlhttp.responseType = 'arraybuffer';
          xmlhttp.onsave = () => {
            localAudioMap[src] = WXGameKit.fs.getCachePath(src);
            handleDownloadEnd(src, true);
          };
          xmlhttp.onsavefail = () => {
            handleDownloadEnd(src, false);
          };
          xmlhttp.onerror = () => {
            handleDownloadEnd(src, false);
          };
          xmlhttp.send();
        }
      } else {
        downloadingAudioMap[src].push({ resolve, reject });
      }
    });
  }));
}

export function resolveSrcForWorker(fullSrc, needDownload) {
  return new Promise((resolve) => {
    if (!fullSrc) return resolve('');

    if (checkLocalFile(fullSrc)) {
      resolve(localAudioMap[fullSrc]);
      handleDownloadEnd(fullSrc, true);
      return;
    }

    if (!needDownload) {
      resolve(fullSrc);
      return;
    }

    downloadAudios(fullSrc)
      .then(() => {
        resolve(localAudioMap[fullSrc] || fullSrc);
      })
      .catch(() => {
        console.warn('[audio-download] 资源下载失败，回退远程 URL:', fullSrc);
        resolve(fullSrc);
      });
  });
}

export default {
  getFullUrl,
  checkLocalFile,
  handleDownloadEnd,
  downloadAudios,
  resolveSrcForWorker,
};
