
mergeInto(LibraryManager.library, {

  JSReportCustomSchema: function (jsonPtr) {
    var json = UTF8ToString(jsonPtr);
    if (typeof GameGlobal.GameDataReporter !== 'object') return;
    var monitor = GameGlobal.GameDataReporter;

    // 注入 cpuprofile 函数名称
    if (typeof monitor.injectCpuProfiler === 'function') {
      monitor.injectCpuProfiler({
        start: function () { wx.startCPUProfiling(); },
        stop: function () { return wx.stopCPUProfiling(); }
      });
    }

    // 注入截帧 API 名称
    if (typeof monitor.injectFrameCapture === 'function') {
      monitor.injectFrameCapture({
        enableFrameCapture: function (opt) { wx.enableFrameCapture(opt); },
        captureFrame: function (opt) { wx.captureFrame(opt); },
        stopFrameCapture: function (opt) { wx.stopFrameCapture(opt); },
        getFrameCaptureState: function (opt) { wx.getFrameCaptureState(opt); }
      });
    }

    if (typeof monitor.reportCustomSchema === 'function') {
      monitor.reportCustomSchema(JSON.parse(json));
    }
  },

  JSReportCustomData: function (jsonPtr) {
    var json = UTF8ToString(jsonPtr);
    if (typeof GameGlobal.GameDataReporter === 'object' && typeof GameGlobal.GameDataReporter.reportCustomData === 'function') {
      GameGlobal.GameDataReporter.reportCustomData(JSON.parse(json));
    }
  },
});
