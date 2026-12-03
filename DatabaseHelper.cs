using Microsoft.Data.Sqlite;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SporteryForFun;

/// <summary>
/// SQLite 访问总线。提供底层连接、通用 SQL 执行能力，并内置基于反射的轻量级 ORM。
/// 传入模型对象即可完成增删改查。
/// 约束：T 必须继承 BasicModel 且具备无参构造函数。
/// </summary>
public sealed class DatabaseHelper<T> : IDisposable where T : BasicModel, new()
{
    private readonly SqliteConnection _connection;
    private bool _disposed;

    // 反射缓存
    private readonly string _tableName;
    private readonly PropertyInfo _idProp;
    private readonly List<PropertyInfo> _columns;

    // JSON 序列化配置（【优化点】忽略大小写，提升反序列化兼容性）
    private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 构造并立即打开数据库（文件不存在会自动创建），随后按 T 自动建表。
    /// </summary>
    public DatabaseHelper(string dbFilePath = "sqliteDb.db")
    {
        if (string.IsNullOrWhiteSpace(dbFilePath))
            throw new ArgumentException("数据库路径不能为空。", nameof(dbFilePath));

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate, // 文件不存在则创建
            Cache = SqliteCacheMode.Shared,        // 共享缓存
            ForeignKeys = true                     // 自动 PRAGMA foreign_keys = ON
        };

        _connection = new SqliteConnection(builder.ConnectionString);
        _connection.Open();

        // 解析 T 的属性元数据（仅做一次，后续复用）
        _tableName = typeof(T).Name;
        _idProp = typeof(T).GetProperty(nameof(BasicModel.Id))
                  ?? throw new InvalidOperationException($"{typeof(T).Name} 缺少 Id 属性。");

        // 获取所有公开、可读写的属性，排除带 [NotMapped] 的属性以及 Id 本身
        _columns = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .Where(p => p.GetCustomAttribute<NotMappedAttribute>() == null)
            .Where(p => p.Name != nameof(BasicModel.Id))
            .ToList();

        EnsureTable(); // 自动建表
    }

    #region 一、建表

    /// <summary>初始化表结构（幂等）。</summary>
    public void Initialize() => EnsureTable();

    /// <summary>按 T 的属性自动建表（如果表已存在则忽略）。</summary>
    private void EnsureTable()
    {
        var defs = new List<string> { "\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT" };
        foreach (var p in _columns)
            defs.Add($"\"{p.Name}\" {GetSqliteType(p.PropertyType)}");

        string sql = $"CREATE TABLE IF NOT EXISTS \"{_tableName}\" ({string.Join(", ", defs)});";
        ExecuteNonQuery(sql);
    }

    #endregion

    #region 二、通用 SQL 执行

    /// <summary>执行增删改语句，返回受影响行数。</summary>
    public int ExecuteNonQuery(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = CreateCommand(sql, parameters);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>查询首行首列，无结果或值为 NULL 时返回 null。</summary>
    public object? ExecuteScalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = CreateCommand(sql, parameters);
        object? result = cmd.ExecuteScalar();
        return result is DBNull ? null : result;
    }

    /// <summary>执行查询，并用 map 委托把每一行映射为对象。</summary>
    public List<TResult> Query<TResult>(string sql, Func<SqliteDataReader, TResult> map, params (string Name, object? Value)[] parameters)
    {
        using var cmd = CreateCommand(sql, parameters);
        using var reader = cmd.ExecuteReader();

        var list = new List<TResult>();
        while (reader.Read())
        {
            list.Add(map(reader));
        }
        return list;
    }

    /// <summary>在事务中执行一组操作，出现异常自动回滚。</summary>
    public void ExecuteInTransaction(Action action)
    {
        using var tx = _connection.BeginTransaction();
        try
        {
            action();
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>暴露底层连接，便于挂载同一事务的自定义命令。</summary>
    public SqliteConnection Connection => _connection;

    #endregion

    #region 三、反射 ORM 操作

    /// <summary>新增一条记录，返回自增主键，并回写到对象的 Id 上。</summary>
    public long Add(T model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));

        string names = string.Join(", ", _columns.Select(p => $"\"{p.Name}\""));
        string marks = string.Join(", ", _columns.Select(p => "$" + p.Name));
        string sql = $"INSERT INTO \"{_tableName}\" ({names}) VALUES ({marks});";

        var args = _columns
            .Select(p => ("$" + p.Name, (object?)ToDbValue(p.GetValue(model), p.PropertyType)))
            .ToArray();

        ExecuteNonQuery(sql, args);

        object? id = ExecuteScalar("SELECT last_insert_rowid();");
        long newId = id is null ? 0 : Convert.ToInt64(id);
        _idProp.SetValue(model, newId);
        return newId;
    }

    /// <summary>按 Id 整条更新，返回是否有行被更新。</summary>
    public bool Update(T model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));

        long id = GetId(model);
        if (id <= 0) throw new InvalidOperationException("更新时对象的 Id 必须大于 0。");

        string sets = string.Join(", ", _columns.Select(p => $"\"{p.Name}\" = ${p.Name}"));
        string sql = $"UPDATE \"{_tableName}\" SET {sets} WHERE \"Id\" = $id;";

        var args = _columns
            .Select(p => ("$" + p.Name, (object?)ToDbValue(p.GetValue(model), p.PropertyType)))
            .Append(("$id", (object?)id))
            .ToArray();

        return ExecuteNonQuery(sql, args) > 0;
    }

    /// <summary>按 Id 删除，返回是否有行被删除。</summary>
    public bool Delete(long id)
        => ExecuteNonQuery($"DELETE FROM \"{_tableName}\" WHERE \"Id\" = $id;", ("$id", id)) > 0;

    /// <summary>按对象删除（取其 Id）。</summary>
    public bool Delete(T model) => Delete(GetId(model));

    /// <summary>按 Id 查询单条，不存在返回 null。</summary>
    public T? GetById(long id)
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" WHERE \"Id\" = $id;";
        var list = Query(sql, MapRow, ("$id", id));
        return list.Count > 0 ? list[0] : null;
    }

    /// <summary>查询全部记录，按 Id 升序。</summary>
    public List<T> GetAll()
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" ORDER BY \"Id\";";
        return Query(sql, MapRow);
    }

    /// <summary>统计总记录数。</summary>
    public long Count()
    {
        object? c = ExecuteScalar($"SELECT COUNT(*) FROM \"{_tableName}\";");
        return c is null ? 0 : Convert.ToInt64(c);
    }

    #endregion

    #region 四、内部类型映射工具

    /// <summary>构造包含 Id 在内的完整列清单。</summary>
    private string ColumnList()
        => "\"Id\"" + (_columns.Count > 0 ? ", " + string.Join(", ", _columns.Select(p => $"\"{p.Name}\"")) : string.Empty);

    private long GetId(T model)
    {
        object? v = _idProp.GetValue(model);
        return v is null ? 0 : Convert.ToInt64(v);
    }

    /// <summary>把数据行映射为 T 对象。</summary>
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

    /// <summary>把 .NET 类型映射为 SQLite 列类型。</summary>
    private static string GetSqliteType(Type t)
    {
        Type u = Nullable.GetUnderlyingType(t) ?? t;

        if (u == typeof(int) || u == typeof(long) || u == typeof(short) || u == typeof(byte) || u == typeof(bool) || u.IsEnum)
            return "INTEGER";

        if (u == typeof(double) || u == typeof(float))
            return "REAL";

        // string / decimal / DateTime / 复杂对象（JSON）均使用 TEXT
        return "TEXT";
    }

    /// <summary>把 C# 属性值转换为可写入 SQLite 的值。</summary>
    private static object ToDbValue(object? value, Type propType)
    {
        if (value is null) return DBNull.Value;

        Type u = Nullable.GetUnderlyingType(propType) ?? propType;

        if (u == typeof(bool)) return (bool)value ? 1 : 0;
        if (u.IsEnum) return Convert.ToInt64(value);
        // 十进制用不变文化格式转换为字符串，防止精度丢失
        if (u == typeof(decimal)) return ((decimal)value).ToString(CultureInfo.InvariantCulture);
        // DateTime 使用 ISO 8601 格式保存，确保无损
        if (u == typeof(DateTime)) return ((DateTime)value).ToString("o", CultureInfo.InvariantCulture);

        if (u == typeof(string) || u == typeof(int) || u == typeof(long) || u == typeof(short) || u == typeof(byte) || u == typeof(double) || u == typeof(float))
            return value;

        // 复杂对象或集合：整体序列化为 JSON
        return JsonSerializer.Serialize(value, propType, _jsonOptions);
    }

    /// <summary>把 SQLite 读取的值还原为 C# 属性类型。</summary>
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
        return JsonSerializer.Deserialize(reader.GetString(index), u, _jsonOptions);
    }

    /// <summary>创建 SqliteCommand 并绑定参数（自动将 null 转为 DBNull）。</summary>
    private SqliteCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;

        if (parameters is { Length: > 0 })
        {
            foreach (var (name, value) in parameters)
                cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return cmd;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connection.Dispose();
    }

    #endregion
}