/**
 * 动态配置文件
 * 此文件由构建脚本自动生成，包含从线上 API 获取的配置
 * 请勿手动修改
 *
 * 默认留空，由使用方的构建脚本按自身 CDN 重新生成本文件。
 */

const dynamicConfig = {
  // 安卓高性能模式包信息（从线上 API 获取）
  ahp: {
    package: {
      apkUrl: '',
      size: 0,
      versionCode: '',
      versionName: '',
    }
  }
};

module.exports = dynamicConfig;
