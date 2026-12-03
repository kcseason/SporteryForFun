namespace SporteryForFun;

/// <summary>
/// 数据库操作的静态包装类，简化调用。每次调用都会自动 using 开启和关闭连接。
/// </summary>
public static class ModelDbHelper<T> where T : BasicModel, new()
{
    // 将数据库路径提取为常量，方便日后统一修改
    private const string DbPath = "sqliteDb.db";

    /// <summary> 新增记录 </summary>
    public static long Add(T model)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.Add(model);
    }

    /// <summary> 更新记录 </summary>
    public static bool Update(T model)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.Update(model);
    }

    /// <summary> 
    /// 根据主键查询单条记录。
    /// 【核心修复】将 int id 改为 long id，解决与 BasicModel 中 long 类型不匹配、可能越界截断的隐患。
    /// </summary>
    public static T? GetById(long id)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.GetById(id);
    }

    /// <summary> 查询全部记录 </summary>
    public static List<T> GetAll()
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.GetAll();
    }

    /// <summary> 
    /// 根据主键删除记录。
    /// 【核心修复】同样将 int id 修正为 long id。
    /// </summary>
    public static bool Delete(long id)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.Delete(id);
    }
}