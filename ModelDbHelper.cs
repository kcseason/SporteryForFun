namespace SporteryForFun;

/// <summary>
/// SQLite 访问总线（由 DbController 与 DatabaseHelper 合并而成）。
/// 既提供底层连接与通用 SQL 执行能力，又内置基于反射的 ORM：
/// 直接传入模型对象即可完成增删改查，无需手写字段。
/// 约束：T 继承 BasicModel（其自身已实现 IDisposable）且具备无参构造函数，例如 HistoryModel。
/// </summary>
public  static class ModelDbHelper<T> where T : BasicModel, new()
{
    public static long Add(T model)
    {
        using var db = new DatabaseHelper<T>("sqliteDb.db");
        return db.Add(model); 
    }

    public static bool Update(T model)
    {
        using var db = new DatabaseHelper<T>("sqliteDb.db");
        return db.Update(model );   
    }

    public static T GetById(int id)
    {
        using var db = new DatabaseHelper<T>("sqliteDb.db");
        return db.GetById(id);
    }

    public static List<T> GetAll()
    {
        using var db = new DatabaseHelper<T>("sqliteDb.db");
        return db.GetAll();
    }

    public static bool Delete(int id)
    {
        using var db = new DatabaseHelper<T>("sqliteDb.db");
        return db.Delete(id);
    }
}
