

import { WEBAudio, unityAudioVolume } from './store';
import workerManager from './audio-worker-manager';

const MSG = workerManager.MSG;

export default {
  WXGetAudioCount() {
    const instances = WEBAudio.audioInstances || {};
    let channelInstances = 0;
    let playingChannels = 0;
    for (const key of Object.keys(instances)) {
      const inst = instances[key];
      if (!inst || !inst.__channelId) continue;
      channelInstances++;
      const snap = workerManager.getSoundChannelSnapshot(inst.__channelId);
      if (snap && !snap.isStopped && snap.paused === false) playingChannels++;
    }

    return {
      innerAudio: Object.keys(workerManager.stateCache).length,
      
      webAudio: playingChannels,
      
      webAudioInstances: channelInstances,
      
      webAudioSnapshot: Object.keys(workerManager.soundChannelCache || {}).length,
      buffer: WEBAudio.audioBufferLength,
    };
  },

  WXSetAudioMute(value) {
    if (typeof value !== 'boolean') return;
    if (WEBAudio.isMute === value) return;
    WEBAudio.isMute = value;

    for (const channelInstance of Object.keys(WEBAudio.audioInstances)) {
      const channel = WEBAudio.audioInstances[+channelInstance];
      if (channel.source) {
        channel.setVolume?.(value ? 0 : unityAudioVolume.get(channel) ?? 1);
      }
    }
    workerManager.postQueued(MSG.AUDIO_SET_MUTE, { value });
  },
};
