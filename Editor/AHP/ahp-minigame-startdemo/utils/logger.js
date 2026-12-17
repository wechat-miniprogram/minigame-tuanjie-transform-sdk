/**
 * 日志工具类
 * 提供统一的日志输出和调试功能
 */

const config = require('../config.js');

class Logger {
  constructor(module = 'Game') {
    this.module = module;
    this.enabled = config.debug;
  }

  /**
   * 格式化日志消息
   */
  _format(level, ...args) {
    const timestamp = new Date().toLocaleTimeString();
    return `[${timestamp}][${this.module}][${level}]`;
  }

  /**
   * 普通日志
   */
  log(...args) {
    if (this.enabled) {
      console.log(this._format('LOG'), ...args);
    }
  }

  /**
   * 信息日志
   */
  info(...args) {
    if (this.enabled) {
      console.log(this._format('INFO'), ...args);
    }
  }

  /**
   * 警告日志
   */
  warn(...args) {
    console.warn(this._format('WARN'), ...args);
  }

  /**
   * 错误日志
   */
  error(...args) {
    console.error(this._format('ERROR'), ...args);
  }

  /**
   * 调试日志
   */
  debug(...args) {
    if (this.enabled && config.env === 'development') {
      console.log(this._format('DEBUG'), ...args);
    }
  }

  /**
   * 分组日志开始
   */
  group(label) {
    if (this.enabled && console.group) {
      console.group(this._format('GROUP') + ' ' + label);
    }
  }

  /**
   * 分组日志结束
   */
  groupEnd() {
    if (this.enabled && console.groupEnd) {
      console.groupEnd();
    }
  }
}

// 导出单例
module.exports = Logger;
