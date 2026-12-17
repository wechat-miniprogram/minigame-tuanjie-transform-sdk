/**
 * 状态管理器
 * 使用状态机模式管理游戏状态
 */

const Logger = require('./logger.js');
const logger = new Logger('StateManager');

// 状态定义
const GameState = {
  INITIALIZING: 'initializing',
  IDLE: 'idle',
  READY_TO_DOWNLOAD: 'ready_to_download',
  DOWNLOADING: 'downloading',
  DOWNLOAD_PAUSED: 'download_paused',
  DOWNLOAD_COMPLETE: 'download_complete',
  LAUNCHING: 'launching',
  LAUNCHED: 'launched',
  ERROR: 'error',
};

// 状态转换规则
const StateTransitions = {
  [GameState.INITIALIZING]: [
    GameState.IDLE,
    GameState.READY_TO_DOWNLOAD,
    GameState.DOWNLOAD_COMPLETE,
    GameState.DOWNLOADING,
    GameState.DOWNLOAD_PAUSED,
    GameState.ERROR,
  ],
  [GameState.IDLE]: [
    GameState.READY_TO_DOWNLOAD,
    GameState.ERROR,
  ],
  [GameState.READY_TO_DOWNLOAD]: [
    GameState.DOWNLOADING,
    GameState.ERROR,
  ],
  [GameState.DOWNLOADING]: [
    GameState.DOWNLOAD_PAUSED,
    GameState.DOWNLOAD_COMPLETE,
    GameState.ERROR,
  ],
  [GameState.DOWNLOAD_PAUSED]: [
    GameState.DOWNLOADING,
    GameState.READY_TO_DOWNLOAD,
    GameState.ERROR,
  ],
  [GameState.DOWNLOAD_COMPLETE]: [
    GameState.LAUNCHING,
    GameState.ERROR,
  ],
  [GameState.LAUNCHING]: [
    GameState.LAUNCHED,
    GameState.ERROR,
  ],
  [GameState.LAUNCHED]: [],
  [GameState.ERROR]: [
    GameState.INITIALIZING,
    GameState.READY_TO_DOWNLOAD,
  ],
};

class StateManager {
  constructor() {
    this.currentState = GameState.INITIALIZING;
    this.previousState = null;
    this.stateData = {
      downloadProgress: 0,
      downloadStatus: '初始化中...',
      error: null,
      canUseVA: false,
      hasCurrentVA: false,
      listenersRegistered: false,
    };
    this.listeners = [];
  }

  /**
   * 获取当前状态
   */
  getState() {
    return this.currentState;
  }

  /**
   * 获取状态数据
   */
  getData(key) {
    return key ? this.stateData[key] : this.stateData;
  }

  /**
   * 设置状态数据
   */
  setData(key, value) {
    if (typeof key === 'object') {
      Object.assign(this.stateData, key);
    } else {
      this.stateData[key] = value;
    }
    this._notifyListeners();
  }

  /**
   * 检查状态转换是否合法
   */
  canTransitionTo(newState) {
    const allowedStates = StateTransitions[this.currentState] || [];
    return allowedStates.includes(newState);
  }

  /**
   * 转换状态
   */
  transitionTo(newState, status, error = null) {
    if (!this.canTransitionTo(newState)) {
      logger.warn(
        `非法状态转换: ${this.currentState} -> ${newState}`
      );
      return false;
    }

    this.previousState = this.currentState;
    this.currentState = newState;
    this.stateData.downloadStatus = status;
    this.stateData.error = error;

    logger.info(`状态转换: ${this.previousState} -> ${newState} - ${status}`);
    this._notifyListeners();
    return true;
  }

  /**
   * 强制设置状态（不检查转换规则）
   */
  forceSetState(newState, status, error = null) {
    this.previousState = this.currentState;
    this.currentState = newState;
    this.stateData.downloadStatus = status;
    this.stateData.error = error;

    logger.warn(`强制状态转换: ${this.previousState} -> ${newState}`);
    this._notifyListeners();
  }

  /**
   * 注册状态变化监听器
   */
  onStateChange(callback) {
    this.listeners.push(callback);
    return () => {
      this.listeners = this.listeners.filter(cb => cb !== callback);
    };
  }

  /**
   * 通知所有监听器
   */
  _notifyListeners() {
    this.listeners.forEach(callback => {
      try {
        callback(this.currentState, this.stateData);
      } catch (error) {
        logger.error('状态监听器错误:', error);
      }
    });
  }

  /**
   * 重置状态
   */
  reset() {
    this.currentState = GameState.INITIALIZING;
    this.previousState = null;
    this.stateData = {
      downloadProgress: 0,
      downloadStatus: '初始化中...',
      error: null,
      canUseVA: false,
      hasCurrentVA: false,
      listenersRegistered: false,
    };
    this._notifyListeners();
  }
}

module.exports = {
  StateManager,
  GameState,
};
