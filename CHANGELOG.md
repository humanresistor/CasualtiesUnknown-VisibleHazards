# Changelog

## 0.2.2
- 移除 `frigiant`（官中「寒霜草」，是植物不是生物）
- 新增 `LiftTickNest`（默认 false）：蜱虫巢穴 `CaveTickSpawner` 不再被抬层级，保留伏击
- README 覆盖表补上官方中文名称

## 0.2.1
- 新增按对象名兜底识别：暗影爬行者（shadecrawler）、洞穴蜱虫（caveticks）等预制体里没有可直接引用组件的敌人
- README 示例改为「暗影爬行者藏在尸体后面」

## 0.2.0
- 性能重构：全图扫描只在换层时做一次；层内改用 `Physics2D.OverlapBoxAll` 补新对象，取消了周期性全局扫描
- 过滤灯光/粒子/特效 sprite，修复"灯光被当成遮挡物、把陷阱抬到 2000"的问题
- 吸血虫（背景层生物）默认不处理，新增 `LiftBloodSucker` 开关
- 新增自动测试模式（`Testing/AutoTest`）：自动过 9 层并输出全图统计报告

## 0.1.0
- 首个可测版本：按遮挡物相对层级提升陷阱与敌人，预取带 + 可见区冻结防跳变
