# VFS Explorer 全局搜索功能实现计划

## 1. 概述

在 VFS Explorer 页面增加全局搜索功能：
- 独立于文件列表和文件夹树的搜索框
- 搜索结果覆盖层展示
- 点击结果后：文件夹树定位到对应文件夹，文件列表筛选对应文件名

## 2. 技术栈

- **框架**: ASP.NET Core Blazor WebAssembly (.NET 10.0)
- **UI库**: Microsoft Fluent UI Blazor (v4.14.1)
- **后端API**: `/vfs/Bundle/search/{*query}` (已存在)

## 3. 文件修改清单

### 3.1 NetworkExplorer.cs
新增搜索方法：
```csharp
public async ValueTask<IEnumerable<string>> SearchAsync(string query, CancellationToken cancellationToken = default)
```

### 3.2 VfsTree.razor
新增公共方法供父组件调用：
```csharp
public async Task SetSelectedFolder(string path)
// 展开所有父路径，定位到目标文件夹
```

### 3.3 VfsFileList.razor
新增外部筛选参数：
```csharp
[Parameter] public string? ExternalFilter { get; set; }
// 当 ExternalFilter 设置时，自动填入搜索框并过滤
```

### 3.4 VfsExplorer.razor
- 顶部添加全局搜索框
- 覆盖式搜索结果列表
- 协调各组件交互

## 4. UI布局

```
┌──────────────────────────────────────────────────────────────────┐
│  🔍 [全局搜索框.......................................]         │
├─────────────────┬──────────────────────────────────────────────┤
│                 │                                              │
│   VfsTree       │          VfsFileList                        │
│   (文件夹树)     │          (文件列表)                        │
│                 │                                              │
└─────────────────┴──────────────────────────────────────────────┘
```

搜索结果覆盖层：
```
┌──────────────────────────────────────────────────────────────────┐
│  🔍 [搜索框: 输入文件名搜索...........................]         │
├──────────────────────────────────────────────────────────────────┤
│                                                                   │
│  搜索结果 (覆盖层)                                                 │
│  ┌─────────────────────────────────────────────────────────────┐ │
│  │  结果1: Persistent/Character/Alice/body_f.png  [定位]      │ │
│  │  结果2: Persistent/Character/Alice/body_f.xx  [定位]        │ │
│  │  ...                                                       │ │
│  └─────────────────────────────────────────────────────────────┘ │
│                                                                   │
│  (无搜索时正常显示树+文件列表)                                      │
│                                                                   │
└──────────────────────────────────────────────────────────────────┘
```

## 5. 交互流程

### 5.1 搜索流程
1. 用户在全局搜索框输入关键词
2. 调用 `NetworkExplorer.SearchAsync(query)` 请求后端
3. 后端返回最多50条匹配结果
4. 覆盖层显示搜索结果列表

### 5.2 点击搜索结果
1. 从完整路径提取文件夹路径：`Persistent/Character/Alice/body_f.png` → `Persistent/Character/Alice`
2. 从完整路径提取文件名：`Persistent/Character/Alice/body_f.png` → `body_f.png`
3. 调用 `VfsTree.SetSelectedFolder(folderPath)` 展开并定位文件夹树
4. 设置 `VfsFileList.ExternalFilter = fileName` 填入筛选框

## 6. 实现步骤

### Step 1: NetworkExplorer.cs
- 新增 `SearchAsync` 方法调用 `/vfs/Bundle/search/{query}`

### Step 2: VfsTree.razor
- 新增 `public async Task SetSelectedFolder(string path)` 方法
- 递归展开父路径，定位并选中目标文件夹

### Step 3: VfsFileList.razor
- 新增 `ExternalFilter` 参数
- 当 `ExternalFilter` 设置时，自动填入 `_searchText` 并过滤

### Step 4: VfsExplorer.razor
- 顶部添加 `FluentSearch` 搜索框
- 新增搜索状态管理 (`_searchQuery`, `_searchResults`, `_isSearching`)
- 新增覆盖层组件显示搜索结果
- 实现 `OnSearchResultClick` 方法协调各组件
