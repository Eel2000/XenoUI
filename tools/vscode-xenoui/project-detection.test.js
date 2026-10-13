const test = require('node:test');
const assert = require('node:assert/strict');
const { isXenoAndroidProject } = require('./project-detection');

test('recognizes a centrally versioned Xeno.SDK project without legacy markers', () => {
  assert.equal(isXenoAndroidProject('<Project Sdk="Xeno.SDK"><TargetFramework>net10.0-android</TargetFramework></Project>'), true);
});

test('recognizes an explicitly versioned, multi-target SDK consumer', () => {
  assert.equal(isXenoAndroidProject('<Project Sdk="Xeno.SDK/0.1.0-preview.2"><TargetFrameworks>net10.0-android;net10.0-ios</TargetFrameworks></Project>'), true);
});

test('preserves discovery for legacy imports', () => {
  assert.equal(isXenoAndroidProject('<Import Project="../../Sdk.props"/><TargetFramework>net10.0-android</TargetFramework>'), true);
});

test('excludes iOS-only and non-Xeno Android projects', () => {
  assert.equal(isXenoAndroidProject('<Project Sdk="Xeno.SDK"><TargetFramework>net10.0-ios</TargetFramework></Project>'), false);
  assert.equal(isXenoAndroidProject('<Project Sdk="Microsoft.NET.Sdk"><TargetFramework>net10.0-android</TargetFramework></Project>'), false);
});
