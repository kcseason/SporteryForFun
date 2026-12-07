namespace SporteryForFun;

// 静态包装：每次调用自动开关一次连接，适合零散的单条读写（批量操作请直接用 DatabaseHelper）。
/// <summary>
/// 数据库操作的静态包装类，简化调用。每次调用都会自动 using 开启和关闭连接。
/// </summary>
public static class ModelDbHelper<T> where T : BasicModel, new()
{
    // 将数据库路径提取为常量，方便日后统一修改
    // 数据库文件路径常量，集中便于修改。
    private const string DbPath = "sqliteDb.db";

    // 新增一条记录并回写自增主键。
    /// <summary> 新增记录 </summary>
    public static long Add(T model)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.Add(model);
    }

    // 更新一条记录。
    /// <summary> 更新记录 </summary>
    public static bool Update(T model)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.Update(model);
    }

    // 按主键查询单条，未找到返回 null。
    /// <summary> 
    /// 根据主键查询单条记录。
    /// 【核心修复】将 int id 改为 long id，解决与 BasicModel 中 long 类型不匹配、可能越界截断的隐患。
    /// </summary>
    public static T? GetById(long id)
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.GetById(id);
    }

    // 查询全部记录。
    /// <summary> 查询全部记录 </summary>
    public static List<T> GetAll()
    {
        using var db = new DatabaseHelper<T>(DbPath);
        return db.GetAll();
    }

    // 按主键删除。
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