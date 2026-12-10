using Microsoft.Data.Sqlite;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SporteryForFun;

// SQLite 访问总线：底层连接 + 通用 SQL + 反射 ORM；约束泛型 T 须继承 BasicModel 且有无参构造函数。
/// <summary>
/// SQLite 访问总线。提供底层连接、通用 SQL 执行能力，并内置基于反射的轻量级 ORM。
/// 传入模型对象即可完成增删改查。
/// 约束：T 必须继承 BasicModel 且具备无参构造函数。
/// </summary>
public sealed class DatabaseHelper<T> : IDisposable where T : BasicModel, new()
{
    // 底层 SQLite 连接；构造时打开，生命周期与实例一致，Dispose 时关闭。
    private readonly SqliteConnection _connection;
    // 是否已释放，避免重复 Dispose。
    private bool _disposed;

    // 反射缓存
    // 缓存类型 T 的类名，作为数据库表名。
    private readonly string _tableName;
    // 缓存 T 上名为 Id 的属性，用于 Add 后把自增主键回写到对象。
    private readonly PropertyInfo _idProp;
    // 缓存除 Id 外、参与持久化的可读写属性（带 [NotMapped] 的除外），只反射一次以复用。
    private readonly List<PropertyInfo> _columns;

    // JSON 序列化配置（【优化点】忽略大小写，提升反序列化兼容性）
    // JSON 序列化选项：反序列化忽略属性名大小写，提升对历史数据的兼容性。
    private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    };

    // 构造：按路径打开数据库（不存在自动创建），解析 T 的属性元数据，并自动建表。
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
            ForeignKeys = true,                    // 自动 PRAGMA foreign_keys = ON
            DefaultTimeout = 30                    // 【修复】命令超时 30 秒：多连接并发写同一库时，降低直接抛 “database is locked” 的概率
        };

        _connection = new SqliteConnection(builder.ConnectionString);
        _connection.Open();

        // 【修复】设置忙等待超时：目标库正被其它连接写锁占用时自动重试，而不是立即抛异常
        using (var pragma = _connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA busy_timeout = 5000;";
            pragma.ExecuteNonQuery();
        }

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

    // 显式初始化入口（幂等），等价于 EnsureTable。
    /// <summary>初始化表结构（幂等）。</summary>
    public void Initialize() => EnsureTable();

    // 依据 T 的属性自动建表：Id 为主键自增，其余属性按类型映射为列；已存在则忽略。
    /// <summary>按 T 的属性自动建表（如果表已存在则忽略）。</summary>
    private void EnsureTable()
    {
        var defs = new List<string> { "\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT" };
        foreach (var p in _columns)
            defs.Add($"\"{p.Name}\" {GetSqliteType(p.PropertyType)}");

        string sql = $"CREATE TABLE IF NOT EXISTS \"{_tableName}\" ({string.Join(", ", defs)});";
        ExecuteNonQuery(sql);

        // 【新增】兼容旧库：表早已存在时，模型后来新增的属性不会自动成为列，
        // 这里比对 PRAGMA table_info，把缺失的列用 ALTER TABLE 补齐（SQLite 加列对新增可空属性安全）。
        EnsureColumns();
    }

    // 旧库自动补列：模型存在、而表中不存在的属性列，逐个 ALTER TABLE ADD COLUMN。
    /// <summary>为已存在的旧表补齐模型新增列（仅加列，不删列、不改类型）。</summary>
    private void EnsureColumns()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = _connection.CreateCommand())
        {
            cmd.CommandText = $"PRAGMA table_info(\"{_tableName}\");";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                // table_info 第 2 列为列名
                existing.Add(reader.GetString(1));
            }
        }

        foreach (var p in _columns)
        {
            if (existing.Contains(p.Name)) continue;
            string alter = $"ALTER TABLE \"{_tableName}\" ADD COLUMN \"{p.Name}\" {GetSqliteType(p.PropertyType)};";
            ExecuteNonQuery(alter);
        }
    }

    #endregion

    #region 二、通用 SQL 执行

    // 执行 INSERT/UPDATE/DELETE 等语句，返回受影响行数；参数以 (名称,值) 形式自动绑定。
    /// <summary>执行增删改语句，返回受影响行数。</summary>
    public int ExecuteNonQuery(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = CreateCommand(sql, parameters);
        return cmd.ExecuteNonQuery();
    }

    // 执行查询并返回首行首列；无结果或为 NULL 时返回 null。
    /// <summary>查询首行首列，无结果或值为 NULL 时返回 null。</summary>
    public object? ExecuteScalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = CreateCommand(sql, parameters);
        object? result = cmd.ExecuteScalar();
        return result is DBNull ? null : result;
    }

    // 执行查询并用委托把每一行映射为对象，返回结果列表。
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

    // 在事务中执行一组操作：成功提交，异常回滚后重新抛出。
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

    // 暴露底层连接，便于在外部挂接同一连接上的自定义命令或事务。
    /// <summary>暴露底层连接，便于挂载同一事务的自定义命令。</summary>
    public SqliteConnection Connection => _connection;

    #endregion

    #region 三、反射 ORM 操作

    // 新增一条记录：按属性拼接列与参数，插入后读取 last_insert_rowid() 并回写到 model.Id，返回新主键。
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

    // 按 Id 整条更新（要求 Id>0），返回是否确有行被更新。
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

    // 按主键删除，返回是否删除了行。
    /// <summary>按 Id 删除，返回是否有行被删除。</summary>
    public bool Delete(long id)
        => ExecuteNonQuery($"DELETE FROM \"{_tableName}\" WHERE \"Id\" = $id;", ("$id", id)) > 0;

    // 按对象主键删除，等价于 Delete(model.Id)。
    /// <summary>按对象删除（取其 Id）。</summary>
    public bool Delete(T model) => Delete(GetId(model));

    // 按主键查询单条记录，未找到返回 null。
    /// <summary>按 Id 查询单条，不存在返回 null。</summary>
    public T? GetById(long id)
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" WHERE \"Id\" = $id;";
        var list = Query(sql, MapRow, ("$id", id));
        return list.Count > 0 ? list[0] : null;
    }

    // 查询表中全部记录，按 Id 升序返回。
    /// <summary>查询全部记录，按 Id 升序。</summary>
    public List<T> GetAll()
    {
        string sql = $"SELECT {ColumnList()} FROM \"{_tableName}\" ORDER BY \"Id\";";
        return Query(sql, MapRow);
    }

    // 返回表中记录总数（SELECT COUNT(*)）。
    /// <summary>统计总记录数。</summary>
    public long Count()
    {
        object? c = ExecuteScalar($"SELECT COUNT(*) FROM \"{_tableName}\";");
        return c is null ? 0 : Convert.ToInt64(c);
    }

    #endregion

    #region 四、内部类型映射工具

    // 生成含 Id 在内的完整列名清单字符串，供 SELECT 使用。
    /// <summary>构造包含 Id 在内的完整列清单。</summary>
    private string ColumnList()
        => "\"Id\"" + (_columns.Count > 0 ? ", " + string.Join(", ", _columns.Select(p => $"\"{p.Name}\"")) : string.Empty);

    // 读取对象 Id 属性值（统一封装反射取值）。
    private long GetId(T model)
    {
        object? v = _idProp.GetValue(model);
        return v is null ? 0 : Convert.ToInt64(v);
    }

    // 把当前数据行按列顺序逐列写回 T 实例（列顺序须与 ColumnList 一致）。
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

    // 把 .NET 类型映射为 SQLite 列类型：整数/bool/枚举→INTEGER，浮点→REAL，其余→TEXT。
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

    // 把属性值转换为其在 SQLite 中的存储形式：bool→0/1、枚举→整数、decimal/DateTime→不变文化字符串、复杂对象→JSON。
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

    // 把 SQLite 中读出的值还原为属性类型（与 ToDbValue 反向对应）。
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

    // 创建 SqliteCommand 并绑定参数，null 自动转为 DBNull。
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

    // 关闭并释放底层连接。
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connection.Dispose();
    }

    #endregion
}