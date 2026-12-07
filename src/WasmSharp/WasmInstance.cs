using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WasmSharp.Exceptions;
using WasmSharp.Execution;
using WasmSharp.Modules;

namespace WasmSharp;

/// <summary>
/// moduleの定義から構築した関数・リソースと、importした共有実体を保持するinstance
/// </summary>
/// <remarks>Exportsは持たせない。exportは名前で取得し、名前と種類の一覧は<see cref="WasmModule.GetExports"/>で取得する。同じ対象の別名export・繰り返し取得・再exportは、同じ関数またはリソース実体を返す</remarks>
public sealed class WasmInstance
{
    /// <summary>
    /// export名から種類とmodule内の添字への対応
    /// </summary>
    private readonly ImmutableDictionary<string, ModuleExport> _exports;

    /// <summary>
    /// このinstanceの元となる静的なmodule定義
    /// </summary>
    internal WasmModule Module { get; }

    /// <summary>
    /// importを先頭に置き、定義関数を続けたmodule全体の関数index表
    /// </summary>
    internal ImmutableArray<WasmFunction> Functions { get; }

    /// <summary>
    /// importを先頭に置いたglobalの実体表
    /// </summary>
    internal ImmutableArray<WasmGlobal> Globals { get; }

    /// <summary>
    /// importを先頭に置いたmemoryの実体表
    /// </summary>
    internal ImmutableArray<WasmMemory> Memories { get; }

    /// <summary>
    /// importを先頭に置いたtableの実体表
    /// </summary>
    internal ImmutableArray<WasmTable> Tables { get; }

    /// <summary>
    /// 宣言順に並ぶ、このinstance固有の要素セグメント実体
    /// </summary>
    internal ImmutableArray<ElementInstance> ElementSegments { get; }

    /// <summary>
    /// 定義順に並ぶ、このinstance固有のデータセグメント実体
    /// </summary>
    internal ImmutableArray<DataInstance> DataSegments { get; }

    /// <summary>
    /// このinstanceが新しい実行コンテキストを開くときのポリシー
    /// </summary>
    public WasmExecutionOptions ExecutionOptions { get; }

    /// <summary>
    /// importを持たないmoduleのinstanceを構築する
    /// </summary>
    /// <param name="module">元となる静的なmodule定義</param>
    /// <param name="options">新しい実行コンテキストを開くときの実行ポリシー</param>
    internal WasmInstance(WasmModule module, WasmExecutionOptions options)
        : this(module, options, [], [], [], []) { }

    /// <summary>
    /// importした実体を接続し、定義関数、リソースとセグメントを順に構築する
    /// </summary>
    /// <param name="module">元となる検証済みのmodule定義</param>
    /// <param name="options">新しい実行コンテキストを開くときの実行ポリシー</param>
    /// <param name="importedFunctions">関数のimport宣言順に並ぶ共有実体</param>
    /// <param name="importedGlobals">globalのimport宣言順に並ぶ共有実体</param>
    /// <param name="importedMemories">memoryのimport宣言順に並ぶ共有実体</param>
    /// <param name="importedTables">tableのimport宣言順に並ぶ共有実体</param>
    internal WasmInstance(
        WasmModule module,
        WasmExecutionOptions options,
        ImmutableArray<WasmFunction> importedFunctions,
        ImmutableArray<WasmGlobal> importedGlobals,
        ImmutableArray<WasmMemory> importedMemories,
        ImmutableArray<WasmTable> importedTables
    )
    {
        Module = module;
        ExecutionOptions = options;
        _exports = module.Exports.ToImmutableDictionary(x => x.Name, StringComparer.Ordinal);
        var functions = ImmutableArray.CreateBuilder<WasmFunction>(importedFunctions.Length + module.Functions.Length);
        functions.AddRange(importedFunctions);
        // Stryker disable once Update: iを減らすとループが終了せず、タイムアウトまで関数を追加し続ける。
        for (var i = 0; i < module.Functions.Length; i++)
        {
            functions.Add(new DefinedFunction(this, (uint)(importedFunctions.Length + i), (uint)i));
        }
        Functions = functions.MoveToImmutable();
        Tables = CreateTables(importedTables, importedGlobals);
        Memories = CreateMemories(importedMemories);
        var globals = ImmutableArray.CreateBuilder<WasmGlobal>(importedGlobals.Length + module.Globals.Length);
        globals.AddRange(importedGlobals);
        foreach (var global in module.Globals)
        {
            var value = ConstantInitializer.Evaluate(
                global.Initializer,
                ImmutableCollectionsMarshal.AsMemory(globals).Span,
                Functions.AsSpan(),
                module.Types.AsSpan(),
                module.SpecVersion
            );
            globals.Add(new WasmGlobal(global.Type, value));
        }
        Globals = globals.MoveToImmutable();
        var elements = ImmutableArray.CreateBuilder<ElementInstance>(module.ElementSegments.Length);
        foreach (var segment in module.ElementSegments)
        {
            var values = new WasmValue[segment.Initializers.Length];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = ConstantInitializer.Evaluate(
                    segment.Initializers[index],
                    Globals.AsSpan(),
                    Functions.AsSpan(),
                    module.Types.AsSpan(),
                    module.SpecVersion
                );
            }
            elements.Add(new ElementInstance(values));
        }
        ElementSegments = elements.MoveToImmutable();
        DataSegments = [.. module.DataSegments.Select(x => new DataInstance(x))];
    }

    /// <summary>
    /// 構築済みの関数とimportしたglobalで初期化式を評価し、定義tableの全要素を初期化する
    /// </summary>
    private ImmutableArray<WasmTable> CreateTables(
        ImmutableArray<WasmTable> importedTables,
        ImmutableArray<WasmGlobal> importedGlobals
    )
    {
        var tables = ImmutableArray.CreateBuilder<WasmTable>(importedTables.Length + Module.Tables.Length);
        tables.AddRange(importedTables);
        foreach (var table in Module.Tables)
        {
            try
            {
                if (table.Initializer.IsEmpty)
                {
                    tables.Add(WasmTable.Create(table.Type));
                    continue;
                }
                var initialValue = ConstantInitializer.Evaluate(
                    table.Initializer,
                    importedGlobals.AsSpan(),
                    Functions.AsSpan(),
                    Module.Types.AsSpan(),
                    Module.SpecVersion
                );
                tables.Add(WasmTable.Create(table.Type, initialValue));
            }
            catch (WasmImplementationLimitException exception)
            {
                throw ResourceLimit(exception, table.ByteOffset, 4);
            }
        }
        return tables.MoveToImmutable();
    }

    /// <summary>
    /// importしたmemoryを先頭に置き、定義memoryを割り当てる
    /// </summary>
    private ImmutableArray<WasmMemory> CreateMemories(ImmutableArray<WasmMemory> importedMemories)
    {
        var memories = ImmutableArray.CreateBuilder<WasmMemory>(importedMemories.Length + Module.Memories.Length);
        memories.AddRange(importedMemories);
        foreach (var memory in Module.Memories)
        {
            try
            {
                memories.Add(WasmMemory.Create(memory.Type));
            }
            catch (WasmImplementationLimitException exception)
            {
                throw ResourceLimit(exception, memory.ByteOffset, 5);
            }
        }
        return memories.MoveToImmutable();
    }

    /// <summary>
    /// 保持上限の例外にセクションIDとバイト位置を付けて返します。
    /// 元の例外にバイト位置がなければ、リソース定義の位置を使います。
    /// </summary>
    private static WasmImplementationLimitException ResourceLimit(
        WasmImplementationLimitException exception,
        long definitionOffset,
        byte sectionId
    )
    {
        var byteOffset = exception.Location?.ByteOffset ?? definitionOffset;
        return new WasmImplementationLimitException(
            exception.Message,
            exception.Reason,
            exception.Limit,
            new WasmFailureLocation(WasmProcessingStage.Instantiate, byteOffset, null, sectionId),
            exception
        );
    }

    /// <summary>
    /// 指定したexport名の関数を取得する
    /// </summary>
    /// <remarks>定義関数の所属instanceは変わらない。ホスト関数を取得元instanceへ固定せず、同じ実体を返す</remarks>
    /// <param name="name">関数のexport名</param>
    /// <returns>呼び出し対象の関数</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名の関数exportが存在しない場合</exception>
    public WasmFunction GetFunction(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Module.FunctionExportIndices.TryGetValue(name, out var index))
        {
            throw new ArgumentException("指定した名前の関数exportが存在しません。", nameof(name));
        }
        return Functions[index];
    }

    /// <summary>
    /// 指定したexport名のglobalに格納された現在値を取得する
    /// </summary>
    /// <param name="name">globalのexport名</param>
    /// <returns>globalに格納されたvalue</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名のglobal exportが存在しない場合</exception>
    public WasmValue GetGlobal(string name)
    {
        return Globals[GetExportIndex(name, WasmExternalKind.Global)].Value;
    }

    /// <summary>
    /// 指定したexport名の共有global実体を取得する
    /// </summary>
    /// <param name="name">globalのexport名</param>
    /// <returns>共有されるglobalの実体</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名のglobal exportが存在しない場合</exception>
    public WasmGlobal GetGlobalResource(string name)
    {
        return Globals[GetExportIndex(name, WasmExternalKind.Global)];
    }

    /// <summary>
    /// 指定したexport名のmemoryを取得する
    /// </summary>
    /// <param name="name">memoryのexport名</param>
    /// <returns>内容とサイズの更新を共有するmemory実体</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名のmemory exportが存在しない場合</exception>
    public WasmMemory GetMemory(string name)
    {
        return Memories[GetExportIndex(name, WasmExternalKind.Memory)];
    }

    /// <summary>
    /// 指定したexport名のtableを取得する
    /// </summary>
    /// <param name="name">tableのexport名</param>
    /// <returns>要素と要素数の更新を共有するtable実体</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名のtable exportが存在しない場合</exception>
    public WasmTable GetTable(string name)
    {
        return Tables[GetExportIndex(name, WasmExternalKind.Table)];
    }

    /// <summary>
    /// export名と種類を照合し、対応する実体表の添字を取得する
    /// </summary>
    /// <param name="name">大文字・小文字を区別して完全一致で照合するexport名</param>
    /// <param name="kind">取得する外部要素の種類</param>
    /// <returns>指定種類の実体表における添字</returns>
    /// <exception cref="ArgumentNullException">nameがnullの場合</exception>
    /// <exception cref="ArgumentException">指定名が存在しないか、種類が一致しない場合</exception>
    private int GetExportIndex(string name, WasmExternalKind kind)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_exports.TryGetValue(name, out var export) || export.Kind != kind)
        {
            throw new ArgumentException("指定した名前と種類のexportが存在しません。", nameof(name));
        }
        return (int)export.Index;
    }

    /// <summary>
    /// tagの取得操作 現在は未実装
    /// </summary>
    /// <param name="name">tagのexport名</param>
    /// <returns>現在は値を返さず、常に例外を送出する</returns>
    /// <exception cref="NotImplementedException">常に送出する</exception>
    public WasmTag GetTag(string name)
    {
        throw new NotImplementedException();
    }
}
