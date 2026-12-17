/**
* 小游戏运行时配置
*
* 配置组成：
* 1. 静态配置（本文件）- 固定的应用配置
* 2. 动态配置（config.dynamic.js）- 构建时从线上 API 注入
*
* 运行时会自动合并两个配置，动态配置优先级更高
*/

// ========== 静态配置（本地固定配置）==========
const staticConfig = {
  // 应用基础信息
  appName: '测试游戏',
  // 导出时由 SDK 替换为 config.ProjectConf.Appid
  appId: '$AHP_APPID',

  // 环境配置
  env: 'production', // 'development' | 'production'
  debug: true,
  version: '1.0.0',

  // 安卓高性能模式配置
  ahp: {
    enabled: true,
    // 与 game.json 里 subpackages.root 一致
    packageName: '/pkgcode/',
  },
};

// ========== 合并动态配置 ==========
let config = staticConfig;

try {
  // 加载构建时生成的动态配置
  const dynamicConfig = require('./config.dynamic.js');

  config = {
    ...staticConfig,
    ...dynamicConfig,
    ahp: {
      ...staticConfig.ahp,
      ...((dynamicConfig && dynamicConfig.ahp) || {}),
    },
  };

  console.log('[Config] 已合并动态配置');
} catch (error) {
  console.log('[Config] 动态配置不存在，使用静态配置');
}

// 导出配置
module.exports = config;

// 也可以导出为全局变量（可选）
if (typeof global !== 'undefined') {
  global.gameConfig = config;
}
