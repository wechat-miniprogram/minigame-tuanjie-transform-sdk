
export function encodePCMToWAV(heapF32, channels, length, sampleRate, ptr) {
  
  if (!heapF32 || !(channels > 0) || !(length > 0) || !(sampleRate > 0) || !(ptr >= 0)) {
    console.warn('[pcm-to-wav] invalid params. channels=' + channels + ' length=' + length
      + ' sampleRate=' + sampleRate + ' ptr=' + ptr);
    return null;
  }

  const bitsPerSample = 16;
  const bytesPerSample = bitsPerSample >> 3;
  const dataSize = channels * length * bytesPerSample;
  const headerSize = 44;
  const totalSize = headerSize + dataSize;

  const buffer = new ArrayBuffer(totalSize);
  const dv = new DataView(buffer);
  const u8 = new Uint8Array(buffer);

  u8[0] = 0x52; u8[1] = 0x49; u8[2] = 0x46; u8[3] = 0x46;
  dv.setUint32(4, totalSize - 8, true);
  u8[8] = 0x57; u8[9] = 0x41; u8[10] = 0x56; u8[11] = 0x45;
  u8[12] = 0x66; u8[13] = 0x6D; u8[14] = 0x74; u8[15] = 0x20;
  dv.setUint32(16, 16, true);                               
  dv.setUint16(20, 1, true);                                
  dv.setUint16(22, channels, true);                         
  dv.setUint32(24, sampleRate, true);                       
  dv.setUint32(28, sampleRate * channels * bytesPerSample, true); 
  dv.setUint16(32, channels * bytesPerSample, true);        
  dv.setUint16(34, bitsPerSample, true);                    
  u8[36] = 0x64; u8[37] = 0x61; u8[38] = 0x74; u8[39] = 0x61;
  dv.setUint32(40, dataSize, true);

  
  const baseF32 = ptr >>> 2;
  let writeOffset = headerSize;

  if (channels === 1) {
    for (let i = 0; i < length; i++) {
      const s = heapF32[baseF32 + i];
      const clipped = s < -1 ? -1 : (s > 1 ? 1 : s);
      const v = (clipped < 0 ? clipped * 0x8000 : clipped * 0x7FFF) | 0;
      dv.setInt16(writeOffset, v, true);
      writeOffset += 2;
    }
  } else {
    for (let i = 0; i < length; i++) {
      for (let c = 0; c < channels; c++) {
        const s = heapF32[baseF32 + length * c + i];
        const clipped = s < -1 ? -1 : (s > 1 ? 1 : s);
        const v = (clipped < 0 ? clipped * 0x8000 : clipped * 0x7FFF) | 0;
        dv.setInt16(writeOffset, v, true);
        writeOffset += 2;
      }
    }
  }

  return buffer;
}

export default {
  encodePCMToWAV,
};
