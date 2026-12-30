/**
* 小游戏主入口
* 安卓高性能模式小包启动：ahp.enterLaunchFlow() + ahp.getDownloadManager()
*/

// ========== 导入配置和模块 ==========
const config = require('./config.js');
const Logger = require('./utils/logger.js');
const { StateManager, GameState } = require('./utils/state-manager.js');

// 与 wasm 启动插件共用 /usr 缓存，拉起 AHP 前暂停 wasm 清理，失败时恢复
function pauseWasmCacheCleanup() {
  try {
    const wfs = (typeof GameGlobal !== 'undefined' && GameGlobal.WXGameKit && GameGlobal.WXGameKit.fs) || null;
    if (wfs && typeof wfs.pause === 'function') wfs.pause();
    else if (wfs && typeof wfs.stopScanTimer === 'function') wfs.stopScanTimer();
  } catch (e) { /* ignore */ }
}
function resumeWasmCacheCleanup() {
  try {
    const wfs = (typeof GameGlobal !== 'undefined' && GameGlobal.WXGameKit && GameGlobal.WXGameKit.fs) || null;
    if (wfs && typeof wfs.resume === 'function') wfs.resume();
    else if (wfs && typeof wfs.startScanTimer === 'function') wfs.startScanTimer(300);
  } catch (e) { /* ignore */ }
}

// ========== 初始化日志和状态管理 ==========
const logger = new Logger('Game');
const stateManager = new StateManager();

let isLaunchFlowRunning = false;

// ========== 初始化画布 ==========
const canvas = wx.createCanvas();
const ctx = canvas.getContext('2d');
const windowInfo = wx.getWindowInfo ? wx.getWindowInfo() : wx.getSystemInfoSync();

canvas.width = windowInfo.screenWidth;
canvas.height = windowInfo.screenHeight;

logger.group('小游戏启动');
logger.info('App Name:', config.appName);
logger.info('App ID:', config.appId);
logger.info('Environment:', config.env);
logger.info('安卓高性能模式 Enabled:', config.ahp.enabled);
logger.groupEnd();

// 业务 jslib 函数表，marker 区由 AHP 转换插件导出时重写
const bizFunctions = {
  // ===== AUTO-GENERATED-FROM-JSLIB-BEGIN =====
  // ===== AUTO-GENERATED-FROM-JSLIB-END =====
};

// 与 game.json 中 AHP 分包 root 一致
const AHP_PACKAGE_NAME = (config.ahp && config.ahp.packageName) || '/pkgcode/';

const AHP_ERROR_TEXT = {
  1000: '参数非法（packageName 未配置）',
  1001: '本地无 AHP 包',
  1002: '当前环境不支持安卓高性能模式',
  1003: 'debugLocal 仅开发版可用',
  1004: '启动模式与入口不匹配',
  1005: '本地没有可用的 AHP 包',
  1006: '启动模式非法',
  2002: '下载失败',
  2003: '下载已取消',
  2004: '更新包超过 60MB，不允许启动期间同步下载',
  3002: '拉起失败',
  4001: '切换模式失败',
  4002: '重启失败',
};

function formatAHPError(err) {
  const code = err && err.code;
  const msg = (err && (err.msg || err.message)) || '';
  const text = AHP_ERROR_TEXT[code] || msg || '未知错误';
  return code ? `[${code}] ${text}` : text;
}

// unityNamespace 注册示例（默认不启用，按需取消注释）

/*
const unityNamespace = {
  DATA_CDN: 'https://your-cdn.example.com/',
  STREAMING_CDN: 'https://your-cdn.example.com/',
  bundleHashLength: 32,
  texturesHashLength: 8,
  texturesPath: 'Assets/Textures',
  needCacheTextures: false,
  maxStorage: 200,
  releaseMemorySize: 0,
  // 非空时 isCacheableFile 不再生效
  cacheableCdnHosts: [
    'https://your-cdn.example.com/',
    // { prefix: 'https://cdn2.example.com/', alias: 'cdn2' },
  ],
  nonCacheableFilePatterns: [
    // '/login',
  ],
  isCacheableFile: (url) => {
    return url.indexOf('.unityweb') !== -1;
  },
  isErasableFile: (info) => {
    return true;
  },
};
*/

/*
const pluginModule = requirePlugin('MiniGameAndroidHighPerformance', {
  enableRequireHostModule: true,
  customEnv: {
    wx: wx,
    unityNamespace: unityNamespace,
  },
});
*/

let createAhp = null;
if (typeof requirePlugin !== 'undefined') {
  try {
    const pluginModule = requirePlugin('MiniGameAndroidHighPerformance', {
      enableRequireHostModule: true,
      customEnv: {
        wx: wx
        // unityNamespace: unityNamespace,
      }
    });
    createAhp = pluginModule && pluginModule.default;
  } catch (error) {
    logger.error('requirePlugin MiniGameAndroidHighPerformance 失败:', error);
  }
} else {
  logger.warn('当前环境没有 requirePlugin，无法加载安卓高性能模式插件');
}

let ahp = null;
if (typeof createAhp === 'function') {
  try {
    ahp = createAhp({
      packageName: AHP_PACKAGE_NAME,
      bizFunctions
    });
  } catch (error) {
    logger.error('createMiniGameAndroidHighPerformance 失败:', error);
    ahp = null;
  }
}

// 插件在 isolatedContext 沙箱内，需宿主显式挂载
if (ahp && typeof GameGlobal !== 'undefined') {
  GameGlobal.WXAhpKit = ahp;
  logger.info('GameGlobal.WXAhpKit 已挂载');
}

// 下载事件必须在 enterLaunchFlow 之前注册
let downloadManager = null;
if (ahp && typeof ahp.getDownloadManager === 'function') {
  try {
    downloadManager = ahp.getDownloadManager();
  } catch (error) {
    logger.error('getDownloadManager 失败:', error);
  }
}

function applyDownloadState(state) {
  if (!state) {
    return;
  }
  if (state.initialized === false) {
    logger.info('下载任务恢复中，暂不更新界面');
    return;
  }

  const progress = Math.max(0, Math.min(100, Math.floor(state.progress || 0)));
  stateManager.setData('downloadProgress', progress);

  switch (state.status) {
    case 'downloading':
      stateManager.forceSetState(GameState.DOWNLOADING, `下载中 ${progress}%`);
      break;
    case 'paused':
      stateManager.forceSetState(GameState.DOWNLOAD_PAUSED, `下载已暂停（${state.pauseReason || 'unknown'}）`);
      break;
    case 'completed':
      stateManager.setData('hasCurrentAHP', true);
      stateManager.forceSetState(GameState.DOWNLOAD_COMPLETE, '下载完成');
      break;
    default:
      // 启动流程中不回退
      if (isLaunchFlowRunning) {
        break;
      }
      stateManager.forceSetState(GameState.READY_TO_DOWNLOAD, '点击屏幕开始启动');
      break;
  }
}

if (downloadManager) {
  downloadManager.onStateChange((state) => {
    logger.info('下载状态变化:', state && state.status, state && state.progress);
    applyDownloadState(state);
  });

  downloadManager.onProgress((data) => {
    const progress = Math.max(0, Math.min(100, Math.floor((data && data.progress) || 0)));
    stateManager.setData('downloadProgress', progress);
    if (stateManager.getState() === GameState.DOWNLOADING) {
      stateManager.setData('downloadStatus', `下载中 ${progress}%`);
    }
  });

  downloadManager.onComplete(() => {
    logger.info('下载完成');
    stateManager.setData({
      downloadProgress: 100,
      hasCurrentAHP: true,
    });
    stateManager.forceSetState(GameState.DOWNLOAD_COMPLETE, '下载完成');
  });

  downloadManager.onFail((err) => {
    logger.error('下载失败:', err);
    stateManager.forceSetState(GameState.ERROR, '下载失败', formatAHPError(err));
  });

  downloadManager.onPause((data) => {
    const reason = (data && data.reason) || 'unknown';
    logger.info('下载已暂停:', reason);
    stateManager.forceSetState(GameState.DOWNLOAD_PAUSED, `下载已暂停（${reason}）`);
  });

  downloadManager.onResume((data) => {
    const reason = (data && data.reason) || 'unknown';
    logger.info('下载已恢复:', reason);
    stateManager.forceSetState(GameState.DOWNLOADING, `下载中 ${stateManager.getData('downloadProgress')}%`);
  });

  downloadManager.onPanelClick((data) => {
    logger.info('下载面板点击:', data && data.panelID, data && data.eventID);
  });

  downloadManager.onPanelHide((panelID) => {
    logger.info('下载面板关闭:', panelID);
  });

  downloadManager.onSwitchFail((err) => {
    logger.error('模式切换 / 重启失败:', err);
    stateManager.forceSetState(GameState.ERROR, '切换失败', formatAHPError(err));
  });

  downloadManager.onBeforeRestart(() => {
    logger.info('插件即将重启小游戏');
  });

  downloadManager.onPanelRequest(() => {
    logger.info('收到下载面板展示请求');
    if (typeof downloadManager.showPanel === 'function') {
      downloadManager.showPanel().catch((err) => {
        logger.warn('showPanel 失败:', formatAHPError(err));
      });
    }
  });

  logger.info('下载单例监听已注册');
}

/**
 * 获取状态对应的颜色
 */
function getStateColor(state) {
  const colorMap = {
    [GameState.INITIALIZING]: '#666666',
    [GameState.IDLE]: '#999999',
    [GameState.READY_TO_DOWNLOAD]: '#007AFF',
    [GameState.DOWNLOADING]: '#34C759',
    [GameState.DOWNLOAD_PAUSED]: '#FF9500',
    [GameState.DOWNLOAD_COMPLETE]: '#34C759',
    [GameState.LAUNCHING]: '#5856D6',
    [GameState.LAUNCHED]: '#30D158',
    [GameState.ERROR]: '#FF3B30',
  };
  return colorMap[state] || '#000000';
}

/**
 * 渲染进度条
 */
function renderProgressBar(x, y, width, height, progress) {
  // 背景
  ctx.fillStyle = '#E5E5EA';
  ctx.fillRect(x, y, width, height);

  // 进度
  ctx.fillStyle = '#34C759';
  ctx.fillRect(x, y, width * (progress / 100), height);

  // 边框
  ctx.strokeStyle = '#C7C7CC';
  ctx.lineWidth = 2;
  ctx.strokeRect(x, y, width, height);

  // 进度文字
  ctx.fillStyle = '#000000';
  ctx.font = `${parseInt(windowInfo.screenWidth / 30)}px Arial`;
  ctx.textAlign = 'center';
  ctx.fillText(`${progress}%`, x + width / 2, y + height / 2 + 5);
  ctx.textAlign = 'left';
}

/**
 * 渲染循环
 */
function renderLoop() {
  // 获取当前状态数据
  const currentState = stateManager.getState();
  const stateData = stateManager.getData();

  // 清空画布
  ctx.fillStyle = '#F2F2F7';
  ctx.fillRect(0, 0, windowInfo.screenWidth, windowInfo.screenHeight);

  const padding = 20;
  const titleSize = parseInt(windowInfo.screenWidth / 20);
  const textSize = parseInt(windowInfo.screenWidth / 28);
  const lineHeight = textSize + 15;

  let currentY = windowInfo.screenHeight / 6;

  // 标题
  ctx.fillStyle = '#000000';
  ctx.font = `bold ${titleSize}px Arial`;
  ctx.fillText(config.appName, padding, currentY);
  currentY += titleSize + 30;

  // 状态指示器
  const stateColor = getStateColor(currentState);
  ctx.fillStyle = stateColor;
  ctx.beginPath();
  ctx.arc(padding + 8, currentY - 8, 8, 0, Math.PI * 2);
  ctx.fill();

  // 状态文字
  ctx.fillStyle = '#000000';
  ctx.font = `${textSize}px Arial`;
  ctx.fillText('状态: ' + stateData.downloadStatus, padding + 25, currentY);
  currentY += lineHeight + 20;

  // 下载进度条
  if (currentState === GameState.DOWNLOADING ||
    (currentState === GameState.DOWNLOAD_PAUSED && stateData.downloadProgress > 0)) {
    const barWidth = windowInfo.screenWidth - padding * 2;
    const barHeight = 30;
    renderProgressBar(padding, currentY, barWidth, barHeight, stateData.downloadProgress);
    currentY += barHeight + 30;
  }

  // 错误信息
  if (stateData.error) {
    ctx.fillStyle = '#FF3B30';
    ctx.font = `${textSize}px Arial`;
    const errorLines = wrapText(ctx, '错误: ' + stateData.error, windowInfo.screenWidth - padding * 2);
    errorLines.forEach(line => {
      ctx.fillText(line, padding, currentY);
      currentY += lineHeight;
    });
    currentY += 20;
  }

  // 操作提示
  if (currentState !== GameState.LAUNCHED) {
    ctx.fillStyle = '#8E8E93';
    ctx.font = `${textSize - 2}px Arial`;
    const hint = getOperationHint(currentState);
    ctx.fillText(hint, padding, windowInfo.screenHeight - 40);
  }

  // 版本信息
  ctx.fillStyle = '#C7C7CC';
  ctx.font = `${textSize - 4}px Arial`;
  ctx.fillText(`v${config.version}`, padding, windowInfo.screenHeight - 15);

  requestAnimationFrame(renderLoop);
}

/**
 * 文字换行处理
 */
function wrapText(context, text, maxWidth) {
  const words = text.split('');
  const lines = [];
  let currentLine = '';

  for (let i = 0; i < words.length; i++) {
    const testLine = currentLine + words[i];
    const metrics = context.measureText(testLine);

    if (metrics.width > maxWidth && currentLine !== '') {
      lines.push(currentLine);
      currentLine = words[i];
    } else {
      currentLine = testLine;
    }
  }
  lines.push(currentLine);
  return lines;
}

/**
 * 获取操作提示
 */
function getOperationHint(state) {
  const hintMap = {
    [GameState.READY_TO_DOWNLOAD]: '💡 点击屏幕启动 安卓高性能模式',
    [GameState.DOWNLOADING]: '⏬ 下载中，请稍候...',
    [GameState.DOWNLOAD_PAUSED]: '⏸ 下载已暂停',
    [GameState.DOWNLOAD_COMPLETE]: '🚀 点击屏幕启动 安卓高性能模式',
    [GameState.ERROR]: '🔄 点击屏幕重试',
  };
  return hintMap[state] || '请等待...';
}

// ========== 用户交互 ==========

async function startAHPLaunch() {
  if (!ahp) {
    logger.warn('安卓高性能模式插件未初始化');
    stateManager.forceSetState(GameState.ERROR, '插件未初始化', '安卓高性能模式插件加载失败');
    return;
  }

  if (isLaunchFlowRunning) {
    logger.info('启动流程进行中，忽略重复点击');
    return;
  }

  isLaunchFlowRunning = true;
  stateManager.forceSetState(GameState.LAUNCHING, '正在进入安卓高性能模式...');

  try {
    logger.info('enterLaunchFlow 开始');
    // 拉起前暂停 wasm 缓存清理
    pauseWasmCacheCleanup();
    await ahp.enterLaunchFlow();

    logger.info('enterLaunchFlow 完成，当前运行模式:', ahp.getStatus && ahp.getStatus());
    stateManager.forceSetState(GameState.LAUNCHED, '安卓高性能模式已启动');
  } catch (error) {
    logger.error('enterLaunchFlow 失败:', error);
    // 拉起失败，恢复 wasm 缓存清理
    resumeWasmCacheCleanup();
    stateManager.forceSetState(GameState.ERROR, '启动失败', formatAHPError(error));
  } finally {
    isLaunchFlowRunning = false;
  }
}

// 注册触摸事件
wx.onTouchEnd(startAHPLaunch);

// ========== 启动应用 ==========

logger.info('启动渲染循环');
requestAnimationFrame(renderLoop);

// 插件就绪后等待点击进入启动流程
if (ahp) {
  logger.info('安卓高性能模式插件就绪，点击屏幕进入启动流程');
  stateManager.forceSetState(GameState.READY_TO_DOWNLOAD, '点击屏幕开始启动');
} else {
  logger.warn('安卓高性能模式插件未初始化');
  stateManager.forceSetState(GameState.ERROR, '插件未初始化', '安卓高性能模式插件加载失败');
}