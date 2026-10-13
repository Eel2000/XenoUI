// Lightweight discovery only; MSBuild remains the authority for evaluated TFMs.
function isXenoAndroidProject(content) {
  return /net\d+\.\d+-android/i.test(content) &&
    (/XenoUI/i.test(content) || /Sdk\.props/i.test(content) || /\bXeno\.SDK\b/i.test(content));
}

module.exports = { isXenoAndroidProject };
