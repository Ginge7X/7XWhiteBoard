# SQLite 迁移计划

0.5.0 继续使用 JSON，不包含 SQLite 驱动或自动切换。先建立稳定的数据与媒体边界，避免下一阶段迁移时重新导入文件。

## 已完成的准备

- `ILibraryRepository.Load / Save` 隔离物理存储；`JsonLibraryRepository` 负责版本读取、原子替换、落盘和备份。
- schema version 5：素材、白板及白板条目均有持久 UUID；白板引用素材 UUID，排列顺序对应堆叠顺序；白板保存 SnapEnabled 自动吸附设置，旧库默认启用。文本条目可无 AssetId，保存 Text / FontSize / TextColor / BackgroundColor；坐标允许负值。
- `Asset.File` 保存库内相对路径或外部绝对引用；`Linked` 标识素材的存储方式。媒体保持原字节，预览为可重建缓存。
- 第一版无 Kind / Linked / StorageMode 的记录默认按图片 / 库内副本 / Copy 读取。旧白板首次升级赋予 ID，保存后稳定。
- 素材库持有独占文件锁，防止不同进程同时修改。

## 建议表结构

`library_meta(schema_version, storage_mode)`；`assets(id, file, name, kind, linked, generated, hash, size, imported, favorite, category_id, notes, original_path, deleted_at, preview_error)`；`asset_colors(asset_id, family, hex)`；`categories(id, name)`；`tags(id, name)`；`asset_tags(asset_id, tag_id)`；`boards(id, name, snap_enabled)`；`board_items(id, board_id, asset_id nullable, is_text, text, font_size, text_color, background_color, x, y, width, height, keep_aspect, z_order)`。

对 hash、imported、name、category_id 建索引；标签使用连接表；搜索可逐步引入 FTS5。白板条目需要独立 ID，同一素材允许在一块白板出现多次。

## 后续实施顺序与验收

1. 增加 SQLite 实现及细粒度查询/增量更新接口，逐步替换目前全量 Load/Save；配合后台导入和虚拟化素材列表，避免仅把 JSON 整体塞进数据库。
2. 在库锁内读取 JSON，备份原文件，以单个事务写入 `library.sqlite.migrating`。媒体不移动、不重命名。
3. 检查行数、UUID、全部白板引用、标签、相对/绝对路径；校验通过再原子提交为 `library.sqlite` 并写迁移标记。中断后仅丢弃未提交临时数据库，不覆盖 JSON。
4. 保留原 JSON 与备份作为回退依据；不要让旧版继续写已迁移库。缺失媒体仍保留记录，不因离线引用使迁移失败。
5. 测试空库、第一版/第二版旧库、重复白板引用、缺失文件、外部引用、中文路径、只读目录、磁盘满、事务中断、大型图库。

在 SQLite 版本验收前，用户继续使用现有 JSON 库；更新时选择同一库路径，无需重导素材。

还需迁移空标签、色系及主色索引、软删除时间、独立宽高、生成素材标记与文本条目。垃圾桶中的素材仍被白板引用，迁移时不得丢弃；旧版未记录的原始路径保持为空，不凭空推断。播放会话和撤销/重做历史是内存状态，不写入 JSON 或数据库。库内 Images/Generated 与 Exports 的文件不移动，引用路径保持有效。
