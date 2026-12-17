
const store = {};

const MP3_BITRATES = {
  3: {
    1: [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, -1],
    2: [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, -1],
    3: [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, -1],
  },
  2: {
    1: [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, -1],
    2: [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, -1],
    3: [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, -1],
  },
};

const MP3_SAMPLERATES = {
  3: [44100, 48000, 32000, -1],   
  2: [22050, 24000, 16000, -1],   
  0: [11025, 12000, 8000, -1],    
};

function parseMp3Header(audioData, fallback) {
  try {
    const total = audioData.byteLength;
    if (total < 128) return fallback;
    const u8 = new Uint8Array(audioData);

    let start = 0;
    if (total > 10 && u8[0] === 0x49 && u8[1] === 0x44 && u8[2] === 0x33) {
      const size = ((u8[6] & 0x7f) << 21) | ((u8[7] & 0x7f) << 14)
        | ((u8[8] & 0x7f) << 7) | (u8[9] & 0x7f);
      start = 10 + size;
    }

    const scanEnd = Math.min(total - 4, start + 65536);
    let pos = start;
    let hdr = null;
    while (pos < scanEnd) {
      if (u8[pos] === 0xFF && (u8[pos + 1] & 0xE0) === 0xE0) {
        const b1 = u8[pos + 1];
        const b2 = u8[pos + 2];
        const b3 = u8[pos + 3];
        const versionBits = (b1 >> 3) & 0x3;
        const layerBits = (b1 >> 1) & 0x3;
        const bitrateIdx = (b2 >> 4) & 0xF;
        const srIdx = (b2 >> 2) & 0x3;
        const channelMode = (b3 >> 6) & 0x3; 

        if (versionBits !== 1 && layerBits !== 0
          && bitrateIdx !== 0 && bitrateIdx !== 15 && srIdx !== 3) {
          const layer = layerBits === 3 ? 1 : (layerBits === 2 ? 2 : 3);
          const versionKey = versionBits === 3 ? 3 : (versionBits === 2 ? 2 : 0);
          const bitrateTable = MP3_BITRATES[versionKey === 3 ? 3 : 2];
          const bitrate = bitrateTable && bitrateTable[layer] ? bitrateTable[layer][bitrateIdx] : -1;
          const sampleRate = (MP3_SAMPLERATES[versionKey] || MP3_SAMPLERATES[3])[srIdx];
          if (bitrate > 0 && sampleRate > 0) {
            hdr = { bitrate, sampleRate, channels: channelMode === 3 ? 1 : 2 };
            break;
          }
        }
      }
      pos++;
    }

    if (!hdr) return fallback;

    const audioBytes = total - start;
    const durationSec = (audioBytes * 8) / (hdr.bitrate * 1000);
    if (!(durationSec > 0) || !isFinite(durationSec)) return fallback;

    const lengthSamples = Math.floor(durationSec * 44100);
    return {
      channels: hdr.channels,
      sampleRate: hdr.sampleRate,
      lengthSamples,
      durationSec,
    };
  } catch (e) {
    return fallback;
  }
}

function parseAudioHeader(audioData) {
  const fallback = { channels: 0, sampleRate: 0, lengthSamples: 0, durationSec: 0 };
  if (!audioData || audioData.byteLength < 44) {
    return fallback;
  }
  try {
    const scanLen = Math.min(audioData.byteLength, 65536);
    const u8 = new Uint8Array(audioData, 0, scanLen);
    if (u8[0] !== 0x52 || u8[1] !== 0x49 || u8[2] !== 0x46 || u8[3] !== 0x46
      || u8[8] !== 0x57 || u8[9] !== 0x41 || u8[10] !== 0x56 || u8[11] !== 0x45
      || u8[12] !== 0x66 || u8[13] !== 0x6D || u8[14] !== 0x74 || u8[15] !== 0x20) {
      return parseMp3Header(audioData, fallback);
    }
    const dv = new DataView(audioData, 0, scanLen);
    const channels = dv.getUint16(22, true);
    const sampleRate = dv.getUint32(24, true);
    const bitsPerSample = dv.getUint16(34, true);
    const bytesPerSample = Math.max(1, bitsPerSample >> 3);

    
    
    const fmtChunkSize = dv.getUint32(16, true);
    let offset = 20 + fmtChunkSize;
    if (!(offset >= 20) || offset + 8 > scanLen) offset = 12;
    let dataSize = 0;
    let guard = 0;
    while (offset + 8 <= scanLen && guard++ < 256) {
      const id0 = u8[offset];
      const id1 = u8[offset + 1];
      const id2 = u8[offset + 2];
      const id3 = u8[offset + 3];
      const size = dv.getUint32(offset + 4, true);
      if (id0 === 0x64 && id1 === 0x61 && id2 === 0x74 && id3 === 0x61) {
        dataSize = size;
        break;
      }
      offset += 8 + size + (size & 1);
    }
    const samplesPerChannel = channels > 0 && bytesPerSample > 0
      ? Math.floor(dataSize / (channels * bytesPerSample))
      : 0;
    const lengthSamples = sampleRate > 0
      ? Math.floor(samplesPerChannel * (44100 / sampleRate))
      : 0;
    const durationSec = (channels > 0 && bytesPerSample > 0 && sampleRate > 0)
      ? dataSize / (channels * bytesPerSample * sampleRate)
      : 0;
    return { channels, sampleRate, lengthSamples, durationSec };
  } catch (e) {
    return fallback;
  }
}

export default {
  set(clipId, meta) {
    store[clipId] = Object.assign({
      url: '',
      length: 0,
      channels: 0,
      sampleRate: 0,
      duration: 0,
      ready: false,
      error: false,
    }, meta);
  },

  get(clipId) {
    return store[clipId];
  },

  update(clipId, patch) {
    const old = store[clipId];
    if (!old) return;
    Object.assign(old, patch);
  },

  delete(clipId) {
    delete store[clipId];
  },

  has(clipId) {
    return !!store[clipId];
  },

  parseAudioHeader,
};
