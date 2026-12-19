---
schema_version: '1.0'
id: demo-product-20260601
revision: 1
title: 模拟｜产品体验周报
date: '2026-06-01'
time: '09:15'
timezone: Asia/Shanghai
category: 产品设计
source: 演示工作室
task_id: demo-product
priority: P1
summary: 一次离线导出的可用性测试，数据均为模拟。
tags: [模拟]
items:
- id: first-export
  title: 第一次导出，用户卡在了哪里？
  priority: P1
  summary: 8 人中有 5 人停在权限页。先解释文件保存位置，再请求访问权限。
  action_required: false
- id: scope
  title: 确认离线导出的交付范围
  priority: P1
  summary: 请在图片与整份文档两种方案中选定首版范围。
  action_required: true
  due_date: "2026-06-01"
- id: quick-tips
  title: 工具栏已补充快捷键提示
  priority: P2
  summary: 光标停留在按钮上可以看到对应的快捷键。
  action_required: false
---

# 模拟｜产品体验周报

## 第一次导出，用户卡在了哪里？

### 观察
参与者都找到了「导出」按钮。权限窗口出现后，**5 人选择了取消**，其中 3 人以为文件要上传到云端。

### 改进方案
在选择目录前告诉用户，文件只会保存在这台电脑上。

- 默认显示上次使用的文件夹。
- 写入成功后，提供「打开所在位置」。
- 取消授权时，保留尚未导出的内容。

### 下轮验证
请另一组参与者独立完成导出，记录成功人数和用时。所有数字均为界面演示用的模拟数据。

## 确认离线导出的交付范围

### 需要决定
首版先支持单张图片，还是让用户一次带走整份文档？

### 两种方案
- **单张图片** 适合分享一个片段，手机上容易查看。
- **整份文档** 适合长期保存，可以保留目录和页码。

### 建议
先支持整份文档，验证目录、分页和离线打开，再按实际需求增加图片选项。

## 工具栏已补充快捷键提示

本轮完成了 6 个常用操作的提示文案。窄窗口下仍然能从菜单找到所有操作。
