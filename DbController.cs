using Microsoft.Data.Sqlite;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SporteryForFun;

// 通用 SQLite 控制器：传入模型对象即可增删改查；内部持有 DatabaseHelper 完成实际连接与 SQL 执行。
/// <summary>通用 SQLite 控制器：直接传入模型对象即可增删改查，无需手写字段。
/// 约束：T 继承 BasicModel 且具备无参构造函数（如 HistoryModel）。
/// 【提示】本类与 DatabaseHelper / ModelDbHelper 功能重叠，当前工程内未发现任何引用，属重复实现；
/// 如无历史包袱可直接删除，保留时其 JSON 行为已与 DatabaseHelper 对齐。
/// </summary>
public sealed class DbController<T> where T : BasicModel, new()
{
    // 内部持有的 DatabaseHelper 实例（负责底层连接与通用 SQL）。
    /// <summary>底层数据库连接封装（构造时已打开，随控制器一同存活）。</summary>
    public DatabaseHelper<T> DbHelper { get; }

    // 缓存表名（T 的类名）。
    private readonly string _tableName;
    // 缓存 Id 属性，用于 Add 后回写自增主键。
    private readonly PropertyInfo _idProp;
    // 参与存储的属性列表（不含 Id）。
    private readonly List<PropertyInfo> _columns;   // 参与存储的属性（不含 Id）

    // 【修复】与 DatabaseHelper 保持一致：反序列化忽略属性名大小写，避免历史数据字段名大小写不一致时反序列化失败。
    private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

    // 构造：创建 DatabaseHelper（此处不能用 using，连接需随控制器存活），解析属性元数据并建表。
    public DbController(string dbPath = "sqliteDb.db")
    {
        // 关键：这里不能用 using，否则连接在构造函数结束时就没了。
        DbHelper = new DatabaseHelper<T>(dbPath);

        _tableName = typeof(T).Name;
        _idProp = typeof(T).GetProperty(nameof(BasicModel.Id))
                  ?? throw new InvalidOperationException($"{typeof(T).Name} 缺少 Id 属性。");

        _columns = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .Where(p => p.GetCustomAttribute<NotMappedAttribute>() == null) // 想排除的字段可打 [NotMapped]
            .Where(p => p.Name != nameof(BasicModel.Id))
            .ToList();

        EnsureTable();
    }

    // 按 T 的属性自动建表（幂等）。
    /// <summary>按 T 的属性自动建表（幂等）。</summary>
    private void EnsureTable()
    {
        var defs = new List<string> { "\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT" };
        foreach (var p in _columns)
            defs.Add($"\"{p.Name}\" {GetSqliteType(p.PropertyType)}");

        string sql = $"CREATE TABLE IF NOT EXISTS \"{_tableName}\" ({string.Join(", ", defs)});";
        DbHelper.ExecuteNonQuery(sql);
    }

    // ==================== 增 ====================

    // 新增记录并回写主键，返回新 Id。
    /// <summary>新增一条记录，返回自增主键，并回写到对象的 Id 上。</summary>
    public long Add(T model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));

        string names = string.Join(", ", _columns.Select(p => $"\"{p.Name}\""));
        string marks = string.Join(", ", _columns.Select(p => "$" + p.Name));
        string sql = $"INSERT INTO \"{_tableName}\" ({names}) VALUES ({marks});";

        var args = _columns
            .Select(p => ("$" + p.Name, ToDbValue(p.GetValue(model), p.PropertyType)))
            .ToArray();

        DbHelper.ExecuteNonQuery(sql, args);

        object? id = DbHelper.ExecuteScalar("SELECT last_insert_rowid();");
        long newId = id is null ? 0 : Convert.ToInt64(id);
        _idProp.SetValue(model, newId);
        return newId;
    }

    // ==================== 改 ====================

    // 按 Id 整条更新，返回是否更新成功。
    /// <summary>按 Id 整条更新，返回是否有行被更新。要求对象的 Id 大于 0。</summary>
    public bool Update(T model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));

        long id = GetId(model);
        if (id <= 0) throw new InvalidOperationException("更新时对象的 Id 必须大于 0。");

        string sets = string.Join(", ", _columns.Select(p => $"\"{p.Name}\" = ${p.Name}"));
        string sql = $"UPDATE \"{_tableName}\" SET {sets} WHERE \"Id\" = $id;";

        var args = _columns
            .Select(p => ("$" + p.Name, ToDbValue(p.GetValue(model), p.PropertyType)))
            .Append(("$id", (object?)id))
            .ToArray();

        return DbHelper.ExecuteNonQuery(sql, args) > 0;
    }

    // ==================== 删 ====================

    // 按主键删除，返回是否删除成功。
    /// <summary>按 Id 删除，返回是否有行被删除。</summary>
    public bool Delete(long id)
        => DbHelper.ExecuteNonQuery($"DELETE FROM \"{_tableName}\" WHERE \"Id\" = $id;", ("$id", id)) > 0;

    // 按对象主键删除。
    /// <summary>按对象（取其 Id）删除。</summary>
    public bool Delete(T model) => Delete(GetId(model));

    // ==================== 查 ====================

    // 按主键查询单条，未找到返回 null。
    /// <summary>按 Id 查询单条，不存在返回 null。</summary>
    public T? GetById(long id)
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" WHERE \"Id\" = $id;";
        var list = DbHelper.Query(sql, MapRow, ("$id", id));
        return list.Count > 0 ? list[0] : null;
    }

    // 查询全部记录（按 Id 升序）。
    /// <summary>查询全部，按 Id 升序。</summary>
    public List<T> GetAll()
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" ORDER BY \"Id\";";
        return DbHelper.Query(sql, MapRow);
    }

    // 统计记录总数。
    /// <summary>统计总数。</summary>
    public long Count()
    {
        object? c = DbHelper.ExecuteScalar($"SELECT COUNT(*) FROM \"{_tableName}\";");
        return c is null ? 0 : Convert.ToInt64(c);
    }

    // ==================== 内部工具 ====================

    // 生成含 Id 的完整列清单。
    private string ColumnList()
        => "\"Id\"" + (_columns.Count > 0
            ? ", " + string.Join(", ", _columns.Select(p => $"\"{p.Name}\""))
            : string.Empty);

    // 读取对象的 Id 值。
    private long GetId(T model)
    {
        object? v = _idProp.GetValue(model);
        return v is null ? 0 : Convert.ToInt64(v);
    }

    // 把数据行映射为 T 实例。
    private T MapRow(SqliteDataReader reader)
    {
        var model = new T();
        _idProp.SetValue(model, reader.GetInt64(0));

        for (int i = 0; i < _columns.Count; i++)
        {
            var p = _columns[i];
            p.SetValue(model, FromDbValue(reader, i + 1, p.PropertyType));
        }
        return model;
    }

    // .NET 类型→SQLite 列类型。
    private static string GetSqliteType(Type t)
    {
        Type u = Nullable.GetUnderlyingType(t) ?? t;

        if (u == typeof(int) || u == typeof(long) || u == typeof(short) ||
            u == typeof(byte) || u == typeof(bool) || u.IsEnum)
            return "INTEGER";

        if (u == typeof(double) || u == typeof(float))
            return "REAL";

        // string / decimal / DateTime / 复杂对象（走 JSON）统一 TEXT
        return "TEXT";
    }

    // 属性值→SQLite 存储值。
    private static object ToDbValue(object? value, Type propType)
    {
        if (value is null) return DBNull.Value;

        Type u = Nullable.GetUnderlyingType(propType) ?? propType;

        if (u == typeof(bool)) return (bool)value ? 1 : 0;
        if (u.IsEnum) return Convert.ToInt64(value);
        if (u == typeof(decimal)) return ((decimal)value).ToString(CultureInfo.InvariantCulture);
        if (u == typeof(DateTime)) return ((DateTime)value).ToString("o", CultureInfo.InvariantCulture);

        if (u == typeof(string) || u == typeof(int) || u == typeof(long) ||
            u == typeof(short) || u == typeof(byte) ||
            u == typeof(double) || u == typeof(float))
            return value;

        // 复杂对象：整体序列化为 JSON 存一列
        return JsonSerializer.Serialize(value, propType, _jsonOptions); // 【修复】与 DatabaseHelper 的序列化选项保持一致
    }

    // SQLite 存储值→属性值；注意此处未启用大小写不敏感的 JSON 选项，与 DatabaseHelper 的做法不一致。
    private static object? FromDbValue(SqliteDataReader reader, int index, Type propType)
    {
        if (reader.IsDBNull(index)) return null;

        Type u = Nullable.GetUnderlyingType(propType) ?? propType;

        if (u == typeof(bool)) return reader.GetInt64(index) != 0;
        if (u.IsEnum) return Enum.ToObject(u, reader.GetInt64(index));
        if (u == typeof(decimal)) return decimal.Parse(reader.GetString(index), CultureInfo.InvariantCulture);
        if (u == typeof(DateTime)) return DateTime.Parse(reader.GetString(index), CultureInfo.InvariantCulture);
        if (u == typeof(string)) return reader.GetString(index);
        if (u == typeof(int)) return (int)reader.GetInt64(index);
        if (u == typeof(long)) return reader.GetInt64(index);
        if (u == typeof(short)) return (short)reader.GetInt64(index);
        if (u == typeof(byte)) return (byte)reader.GetInt64(index);
        if (u == typeof(double)) return reader.GetDouble(index);
        if (u == typeof(float)) return (float)reader.GetDouble(index);

        // 复杂对象：JSON 反序列化
        return JsonSerializer.Deserialize(reader.GetString(index), u, _jsonOptions); // 【修复】启用大小写不敏感选项
    }
}
