// Lightweight discovery only; MSBuild remains the authority for evaluated TFMs.
function isXenoProject(content) {
  return /XenoUI/i.test(content) || /Sdk\.props/i.test(content) || /\bXeno\.SDK\b/i.test(content);
}

function isXenoAndroidProject(content) {
  return /net\d+\.\d+-android/i.test(content) && isXenoProject(content);
}

module.exports = { isXenoProject, isXenoAndroidProject };
