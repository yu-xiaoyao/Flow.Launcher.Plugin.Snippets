using System;
using System.Collections.Generic;
using System.IO;
using Flow.Launcher.Plugin.Snippets.Model;
using Flow.Launcher.Plugin.Snippets.Util;
using JetBrains.Annotations;
using Microsoft.Data.Sqlite;

namespace Flow.Launcher.Plugin.Snippets.Sqlite;

public class MsSqliteSnippetManage : SnippetManage
{
    public const string DbFileName = "snippets.db";

    /**
    * version match plugin version
    */
    private const string TABLE_NAME_V2 = "snippets";

    private const string TABLE_NAME_V3 = "snippets_3";

    private const string TABLE_NAME_FOLDER_V3 = "folder_3";

    /// <summary>
    /// current table name
    /// </summary>
    private const string TABLE_NAME = TABLE_NAME_V3;

    private const string TABLE_NAME_FOLDER = TABLE_NAME_FOLDER_V3;

    // v2 Table DDL
    [Obsolete] private const string TableDDL2 =
        $"create table {TABLE_NAME_V2} (key varchar(200) not null primary key, value text not null, score int not null default 0, update_time datetime not null DEFAULT CURRENT_TIMESTAMP, create_time datetime not null DEFAULT CURRENT_TIMESTAMP)";

    private const string QueryAllSql2 = $"SELECT key, value, score, update_time from {TABLE_NAME_V2}";


    //language=SQL
    private const string TableDDL3 = $"""
                                      create table {TABLE_NAME}
                                      (
                                          id          BIGINT       NOT NULL PRIMARY KEY,
                                          name        varchar(200) NOT NULL,
                                          value       text         NOT NULL,
                                          order_num   BIGINT       NOT NULL,
                                          create_time datetime     NOT NULL,
                                          update_time datetime     NOT NULL,
                                          favorites   INTEGER      NOT NULL default 0,
                                          syntax      varchar(100),
                                          folder_id   BIGINT
                                      )
                                      """;

    private const string QueryAllSql3 =
        $"SELECT s.id, s.name, s.value, s.order_num, s.create_time, s.update_time, s.favorites, s.syntax, f.id as folder_id, f.name as folder_name FROM {TABLE_NAME} s left join {TABLE_NAME_FOLDER} f on s.folder_id = f.id";

    private const string QueryAllSql = QueryAllSql3;

    /// <summary>
    /// V3 Folder DDL
    /// name: Ignore case
    /// </summary>
    //language=SQL
    private const string FolderTableDDL3 = $"""
                                            create table {TABLE_NAME_FOLDER}
                                            (
                                                id          BIGINT             NOT NULL PRIMARY KEY,
                                                name        varchar(200)       NOT NULL UNIQUE COLLATE NOCASE,
                                                order_num   BIGINT             NOT NULL,
                                                create_time DATETIME           NOT NULL,
                                                update_time DATETIME           NOT NULL
                                            )
                                            """;

    private const string FolderQueryAllSql3 =
        $"select id, name, order_num, create_time, update_time from {TABLE_NAME_FOLDER}";

    private const string FolderQueryAllSql = FolderQueryAllSql3;

    private readonly string _connectionString;

    private KeywordMatchMode _keywordMatchMode;

    private readonly Func<string, string, bool> _likeFunc2;
    private readonly bool _isDeterministic;

    public MsSqliteSnippetManage(string dbDir, Func<string, string, bool> likeFunc2, bool isDeterministic = false)
    {
        _likeFunc2 = likeFunc2;
        _isDeterministic = isDeterministic;

        var dbPath = Path.Combine(dbDir, DbFileName);
        _connectionString = $"Data Source={dbPath}";
        InnerLogger.Logger.Debug($"_connectionString: {_connectionString}");
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        if (_keywordMatchMode == KeywordMatchMode.Flow_FuzzySearch && _likeFunc2 != null)
        {
            // Overwrite native like Function
            // isDeterministic: true, Sqlite will cache search result
            try
            {
                connection.CreateFunction("like", _likeFunc2, _isDeterministic);
            }
            catch (Exception e)
            {
                InnerLogger.Logger.Error($"Sqlite.CreateFunction. {e.Message}", e);
            }
        }

        return connection;
    }

    public void SetKeywordMatchMode(KeywordMatchMode keywordMatchMode)
    {
        _keywordMatchMode = keywordMatchMode;
    }

    /// <summary>
    /// LIKE 条件片段，配套 <see cref="LikePattern.Contains"/> 使用。
    ///
    /// Sql_Like 模式由 SQLite 内置实现处理，必须加 <c>ESCAPE</c> 子句转义才会生效；
    /// Flow_FuzzySearch 模式下的 like 已在 <see cref="OpenConnection"/> 里被换成自定义函数，
    /// 而 SQLite 遇到 <c>ESCAPE</c> 会去调三参数版本 like(x,y,z)，从而**绕过**自定义函数
    /// （退回内置 LIKE），所以这里不加 ESCAPE，由自定义函数自己反转义。
    /// </summary>
    private string LikeCondition(string column, string parameter) =>
        _keywordMatchMode == KeywordMatchMode.Sql_Like
            ? $"{column} like {parameter}{LikePattern.EscapeClause}"
            : $"{column} like {parameter}";

    public void Init(bool needUpdate)
    {
        // Folder 
        const string queryFolder = $"SELECT name FROM sqlite_master WHERE type='table' AND name='{TABLE_NAME_FOLDER}';";
        using var connection = OpenConnection();
        using var folderCommand = new SqliteCommand(queryFolder, connection);
        var folderResult = folderCommand.ExecuteScalar();
        if (folderResult == null)
        {
            // create Folder table
            using var createTableCommand = new SqliteCommand(FolderTableDDL3, connection);
            createTableCommand.ExecuteNonQuery();
        }

        // Snippets
        const string query = $"SELECT name FROM sqlite_master WHERE type='table' AND name='{TABLE_NAME}';";
        using var command = new SqliteCommand(query, connection);
        var result = command.ExecuteScalar();
        if (result == null)
        {
            // create table
            using var createTableCommand = new SqliteCommand(TableDDL3, connection);
            createTableCommand.ExecuteNonQuery();

            if (needUpdate)
            {
                // merge v2 data to current, after Table is Created
                _mergeV2DataListToV3(connection);
            }
        }
    }

    #region 版本更新-表数据迁移

    private void _mergeV2DataListToV3(SqliteConnection connection)
    {
        const string query = $"SELECT name FROM sqlite_master WHERE type='table' AND name='{TABLE_NAME_V2}';";
        using var command = new SqliteCommand(query, connection);
        var result = command.ExecuteScalar();

        var list = new List<SnippetModel>();

        if (result != null)
        {
            // read all data
            using var queryCommand = new SqliteCommand(QueryAllSql2, connection);
            using var reader = queryCommand.ExecuteReader();
            while (reader.Read())
            {
                var key = reader.GetString(0);
                var value = reader.GetString(1);
                var score = reader.GetInt32(2);
                var updateTime = reader.IsDBNull(3) ? DateTime.Now : reader.GetDateTime(3);
                list.Add(new SnippetModel
                {
                    Id = IdHelper.NewId(),
                    Name = key,
                    Value = value,
                    OrderNum = score,
                    CreateTime = updateTime,
                    UpdateTime = updateTime
                });
            }
        }

        if (list.Count <= 0) return;

        InnerLogger.Logger.Info($"Upgrade v2 data to v3. merge.size = {list.Count}");

        var transaction = connection.BeginTransaction();
        foreach (var sm in list)
            _addSnippet(connection, sm, transaction);
        transaction.Commit();
    }

    private void _updateSnippetsTableByVersion(SqliteConnection connection)
    {
        // version 3.x.x support folder

        var existFavorites = _checkTableColumnExists(connection, TABLE_NAME, "favorites");
        InnerLogger.Logger.Debug($"UpdateTableQuery: {TABLE_NAME}. favorites: {existFavorites}");
        if (!existFavorites)
        {
            //language=SQL
            const string alterSql = $"alter table {TABLE_NAME} add column favorites INTEGER not null default 0";
            _alertTable(connection, alterSql);
        }

        var existSyntax = _checkTableColumnExists(connection, TABLE_NAME, "syntax");
        InnerLogger.Logger.Debug($"UpdateTableQuery: {TABLE_NAME}. syntax: {existSyntax}");
        if (!existSyntax)
        {
            //language=SQL
            const string alterSql = $"alter table {TABLE_NAME} add column syntax varchar(100)";
            _alertTable(connection, alterSql);
        }

        var existFolder = _checkTableColumnExists(connection, TABLE_NAME, "folder_id");
        InnerLogger.Logger.Debug($"UpdateTableQuery: {TABLE_NAME}. folder_id: {existFolder}");
        if (!existFolder)
        {
            //language=SQL
            const string alterSql = $"alter table {TABLE_NAME} add column folder_id BIGINT";
            _alertTable(connection, alterSql);
        }
    }


    private bool _checkTableColumnExists(SqliteConnection connection, string tableName, string columnName)
    {
        using var cmd = new SqliteCommand($"PRAGMA table_info({tableName})", connection);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            // "name" ignoreCase
            if (reader["name"].ToString().Equals(columnName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void _alertTable(SqliteConnection connection, string sql)
    {
        using var cmd = new SqliteCommand(sql, connection);
        cmd.ExecuteNonQuery();
    }

    #endregion

    private SnippetModel _readSnippetModel(SqliteDataReader reader)
    {
        return new SnippetModel
        {
            Id = reader.GetInt64(0),
            Name = reader.GetString(1),
            Value = reader.GetString(2),
            OrderNum = reader.GetInt64(3),
            CreateTime = reader.GetDateTime(4),
            UpdateTime = reader.GetDateTime(5),
            Faviorites = reader.GetInt32(6),
            Syntax = reader.IsDBNull(7) ? null : reader.GetString(7),
            FolderId = reader.IsDBNull(8) ? null : reader.GetInt64(8),
            FolderName = reader.IsDBNull(9) ? null : reader.GetString(9),
        };
    }


    public SnippetModel GetByKey(string key)
    {
        const string sql = $"{QueryAllSql} where s.key = @key";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@key", key);
        using var reader = command.ExecuteReader();
        return reader.Read() ? _readSnippetModel(reader) : null;
    }

    public SnippetModel GetSnippetById(long id)
    {
        const string sql = $"{QueryAllSql} where s.id = @id";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? _readSnippetModel(reader) : null;
    }

    public List<SnippetModel> List(string name = null, string value = null, bool? favorites = null,
        long? folderId = null, string folderName = null, int limit = -1)
    {
        var sql = $"{QueryAllSql} where 1=1";

        if (!string.IsNullOrEmpty(name))
            sql += $" and {LikeCondition("s.name", "@name")}";

        if (!string.IsNullOrEmpty(value))
            sql += $" and {LikeCondition("s.value", "@value")}";

        if (favorites != null)
            sql += " and s.favorites = @favorites";

        if (folderId != null)
            sql += " and f.id = @folder_id";

        if (!string.IsNullOrEmpty(folderName))
            sql += $" and {LikeCondition("f.name", "@folder_name")}";

        sql += " order by s.order_num desc";
        if (limit > 0)
            sql += $" limit {limit}";

        InnerLogger.Logger.Debug($"List.sql: {sql}");
        InnerLogger.Logger.Debug(
            $"List.params: name:{name}. value:{value}. favorites:{favorites}. folder_id:{folderId}. folderName:{folderName}");

        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        if (!string.IsNullOrEmpty(name))
            command.Parameters.AddWithValue("@name", LikePattern.Contains(name));

        if (!string.IsNullOrEmpty(value))
            command.Parameters.AddWithValue("@value", LikePattern.Contains(value));

        if (favorites != null)
            command.Parameters.AddWithValue("@favorites", Utils.BoolToInt(favorites));

        if (folderId != null)
            command.Parameters.AddWithValue("@folder_id", folderId);

        if (!string.IsNullOrEmpty(folderName))
            command.Parameters.AddWithValue("@folder_name", LikePattern.Contains(folderName));

        using var reader = command.ExecuteReader();
        var result = new List<SnippetModel>();
        while (reader.Read())
        {
            result.Add(_readSnippetModel(reader));
        }

        return result;
    }

    public List<SnippetModel> ListRecent(string name = null, string value = null, string folderName = null,
        int limit = 20)
    {
        var sql = $"{QueryAllSql} where 1=1";

        if (!string.IsNullOrEmpty(name))
            sql += $" and {LikeCondition("s.name", "@name")}";

        if (!string.IsNullOrEmpty(value))
            sql += $" and {LikeCondition("s.value", "@value")}";

        if (!string.IsNullOrEmpty(folderName))
            sql += $" and {LikeCondition("f.name", "@folder_name")}";

        sql += $" order by s.update_time desc limit {limit}";

        InnerLogger.Logger.Debug($"ListRecent: {sql}");

        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        if (!string.IsNullOrEmpty(name))
            command.Parameters.AddWithValue("@name", LikePattern.Contains(name));

        if (!string.IsNullOrEmpty(value))
            command.Parameters.AddWithValue("@value", LikePattern.Contains(value));

        if (!string.IsNullOrEmpty(folderName))
            command.Parameters.AddWithValue("@folder_name", LikePattern.Contains(folderName));

        using var reader = command.ExecuteReader();
        var result = new List<SnippetModel>();
        while (reader.Read())
        {
            result.Add(_readSnippetModel(reader));
        }

        return result;
    }

    public List<SnippetModel> ListNoFolder(string name = null, string value = null)
    {
        var sql = $"{QueryAllSql} where 1=1";

        if (!string.IsNullOrEmpty(name))
            sql += $" and {LikeCondition("s.name", "@name")}";

        if (!string.IsNullOrEmpty(value))
            sql += $" and {LikeCondition("s.value", "@value")}";

        sql += " and f.id is null order by s.order_num desc";

        InnerLogger.Logger.Debug($"ListNoFolder: {sql}");

        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        if (!string.IsNullOrEmpty(name))
            command.Parameters.AddWithValue("@name", LikePattern.Contains(name));

        if (!string.IsNullOrEmpty(value))
            command.Parameters.AddWithValue("@value", LikePattern.Contains(value));

        using var reader = command.ExecuteReader();
        var result = new List<SnippetModel>();
        while (reader.Read())
            result.Add(_readSnippetModel(reader));
        return result;
    }

    public bool Add(string name, string value, string syntax = null, bool? favorites = null,
        long? folderId = null)
    {
        var now = DateTimeUtil.TrimMilliseconds(DateTime.Now);
        var id = IdHelper.NewId();
        var sm = new SnippetModel
        {
            Id = id,
            Name = name,
            Value = value,
            OrderNum = id,
            CreateTime = now,
            UpdateTime = now,
            Faviorites = Utils.BoolToInt(favorites),
            Syntax = syntax,
            FolderId = folderId
        };
        return Add(sm);
    }

    public bool Add(SnippetModel sm)
    {
        using var connection = OpenConnection();
        return _addSnippet(connection, sm) > 0;
    }

    public MarkdownImportWriteResult ImportMarkdown(IReadOnlyList<MarkdownImportItem> items, string folderName)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            FolderModel folder = null;
            if (!string.IsNullOrEmpty(folderName))
            {
                folder = _getFolder(connection, folderName, transaction);
                if (folder == null)
                {
                    folder = CreateFolderModel(folderName);
                    _addFolder(connection, folder, transaction);
                }
            }

            var existing = new HashSet<string>(
                _listSnippetNames(connection, folder?.Id, transaction),
                StringComparer.OrdinalIgnoreCase);
            var imported = 0;
            var skipped = 0;
            foreach (var item in items)
            {
                if (!existing.Add(item.Name))
                {
                    skipped++;
                    continue;
                }

                var now = DateTimeUtil.TrimMilliseconds(DateTime.Now);
                var model = new SnippetModel
                {
                    Id = IdHelper.NewId(),
                    Name = item.Name,
                    Value = item.Value,
                    OrderNum = IdHelper.NewId(),
                    CreateTime = now,
                    UpdateTime = now,
                    FolderId = folder?.Id,
                };
                _addSnippet(connection, model, transaction);
                imported++;
            }

            transaction.Commit();
            return new MarkdownImportWriteResult { ImportedCount = imported, SkippedCount = skipped };
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private int _addSnippet(SqliteConnection connection, SnippetModel sm,
        [CanBeNull] SqliteTransaction transaction = null)
    {
        const string sql =
            $"insert into {TABLE_NAME} (id, name, value, order_num, create_time, update_time, favorites, syntax, folder_id) values (@id, @name, @value, @order_num, @create_time, @update_time, @favorites, @syntax, @folder_id)";

        using var command = new SqliteCommand(sql, connection);
        if (transaction != null)
            command.Transaction = transaction;
        
        command.Parameters.AddWithValue("@id", sm.Id);
        command.Parameters.AddWithValue("@name", sm.Name);
        command.Parameters.AddWithValue("@value", sm.Value);
        command.Parameters.AddWithValue("@order_num", sm.OrderNum);
        command.Parameters.AddWithValue("@create_time", sm.CreateTime);
        command.Parameters.AddWithValue("@update_time", sm.UpdateTime);
        command.Parameters.AddWithValue("@favorites", sm.Faviorites);
        command.Parameters.AddWithValue("@syntax", (object)sm.Syntax ?? DBNull.Value);
        command.Parameters.AddWithValue("@folder_id", (object)sm.FolderId ?? DBNull.Value);
        return command.ExecuteNonQuery();
    }

    public bool RemoveSnippetById(long id)
    {
        const string sql = $"delete from {TABLE_NAME} where id = @id";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        return command.ExecuteNonQuery() > 0;
    }

    // public bool RemoveByKey(string key)
    // {
    //     const string sql = $"delete from {TABLE_NAME} where key = @key";
    //     using var connection = new SQLiteConnection(_connectionString);
    //     using var command = new SQLiteCommand(sql, connection);
    //     command.Parameters.AddWithValue("@key", key);
    //     return command.ExecuteNonQuery() > 0;
    // }

    public bool UpdateSnippetById(long id, string name = null, string value = null, string syntax = null,
        long? orderNum = null,
        long? folderId = null,
        bool? favorites = null)
    {
        if (string.IsNullOrEmpty(name) &&
            string.IsNullOrEmpty(value) &&
            string.IsNullOrEmpty(syntax) &&
            orderNum == null &&
            folderId == null &&
            favorites == null)
        {
            return false;
        }

        var updateSqls = new List<string>();
        if (!string.IsNullOrEmpty(name))
            updateSqls.Add("name = @name");
        if (!string.IsNullOrEmpty(value))
            updateSqls.Add("value = @value");
        if (!string.IsNullOrEmpty(syntax))
            updateSqls.Add("syntax = @syntax");
        if (orderNum != null)
            updateSqls.Add("order_num = @order_num");
        if (folderId != null)
            updateSqls.Add("folder_id = @folder_id");
        if (favorites != null)
            updateSqls.Add("favorites = @favorites");
        updateSqls.Add("update_time = @update_time");

        var updateSql = string.Join(", ", updateSqls);
        var sql = $"update {TABLE_NAME} set {updateSql} where id = @id";

        InnerLogger.Logger.Info($"UpdateByKey: {sql}");

        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        if (!string.IsNullOrEmpty(name))
            command.Parameters.AddWithValue("@name", name);
        if (!string.IsNullOrEmpty(value))
            command.Parameters.AddWithValue("@value", value);
        if (!string.IsNullOrEmpty(syntax))
            command.Parameters.AddWithValue("@syntax", syntax);
        if (orderNum != null)
            command.Parameters.AddWithValue("@order_num", orderNum);
        if (folderId != null)
            command.Parameters.AddWithValue("@folder_id", folderId);
        if (favorites != null)
            command.Parameters.AddWithValue("@favorites", Utils.BoolToInt(favorites));

        command.Parameters.AddWithValue("@update_time", DateTimeUtil.TrimMilliseconds(DateTime.Now));
        command.Parameters.AddWithValue("@id", id);

        return command.ExecuteNonQuery() > 0;
    }

    public bool UpdateSnippetAlwaysById(long id, string name, string value, long orderNum, string syntax = null,
        long? folderId = null, bool? favorites = null)
    {
        var updateSqls = new List<string>();
        updateSqls.Add("name = @name");
        updateSqls.Add("value = @value");
        updateSqls.Add("order_num = @order_num");
        updateSqls.Add("syntax = @syntax");
        updateSqls.Add("folder_id = @folder_id");
        updateSqls.Add("favorites = @favorites");
        updateSqls.Add("update_time = @update_time");

        var updateSql = string.Join(", ", updateSqls);
        var sql = $"update {TABLE_NAME} set {updateSql} where id = @id";

        InnerLogger.Logger.Info($"UpdateByKey: {sql}");

        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@value", value);
        command.Parameters.AddWithValue("@order_num", orderNum);
        command.Parameters.AddWithValue("@syntax", (object)syntax ?? DBNull.Value);
        command.Parameters.AddWithValue("@folder_id", (object)folderId ?? DBNull.Value);
        command.Parameters.AddWithValue("@favorites", favorites == null ? null : Utils.BoolToInt(favorites));
        command.Parameters.AddWithValue("@update_time", DateTimeUtil.TrimMilliseconds(DateTime.Now));
        command.Parameters.AddWithValue("@id", id);

        return command.ExecuteNonQuery() > 0;
    }

    public void Clear()
    {
        const string sql = $"delete from {TABLE_NAME}";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    public void ResetAllScore()
    {
        const string sql = $"update {TABLE_NAME} set order_num = id";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    public FolderModel GetFolder(string name)
    {
        using var connection = OpenConnection();
        return _getFolder(connection, name);
    }

    private FolderModel _getFolder(SqliteConnection connection, string name, SqliteTransaction transaction = null)
    {
        const string sql = $"{FolderQueryAllSql} where name = @name";
        using var command = new SqliteCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@name", name);
        using var reader = command.ExecuteReader();

        return reader.Read() ? _readFolderModel(reader) : null;
    }

    public FolderModel CreateFolderModel(string name, long? orderNum = null)
    {
        var id = IdHelper.NewId();
        var num = orderNum ?? id;
        var now = DateTimeUtil.TrimMilliseconds(DateTime.Now);
        return new FolderModel
        {
            Id = id,
            Name = name,
            OrderNum = num,
            CreateTime = now,
            UpdateTime = now,
        };
    }

    public bool AddFolder(string name, long? orderNum = null)
    {
        var fm = CreateFolderModel(name, orderNum);
        return AddFolder(fm);
    }

    public bool AddFolder(FolderModel fm)
    {
        const string sql =
            $"replace into {TABLE_NAME_FOLDER} (id, name, order_num, create_time, update_time) values (@id, @name, @order_num, @create_time, @update_time)";
        using var connection = OpenConnection();

        var dbFm = _getFolder(connection, fm.Name);
        if (dbFm != null)
        {
            InnerLogger.Logger.Warn($"Create folder failed. cause folder name is exists : {dbFm.Name}");
            return false;
        }

        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@id", fm.Id);
        command.Parameters.AddWithValue("@name", fm.Name);
        command.Parameters.AddWithValue("@order_num", fm.OrderNum);
        command.Parameters.AddWithValue("@create_time", fm.CreateTime);
        command.Parameters.AddWithValue("@update_time", fm.UpdateTime);
        return command.ExecuteNonQuery() > 0;
    }

    private int _addFolder(SqliteConnection connection, FolderModel fm, SqliteTransaction transaction)
    {
        const string sql =
            $"insert into {TABLE_NAME_FOLDER} (id, name, order_num, create_time, update_time) values (@id, @name, @order_num, @create_time, @update_time)";
        using var command = new SqliteCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@id", fm.Id);
        command.Parameters.AddWithValue("@name", fm.Name);
        command.Parameters.AddWithValue("@order_num", fm.OrderNum);
        command.Parameters.AddWithValue("@create_time", fm.CreateTime);
        command.Parameters.AddWithValue("@update_time", fm.UpdateTime);
        return command.ExecuteNonQuery();
    }

    private IEnumerable<string> _listSnippetNames(SqliteConnection connection, long? folderId,
        SqliteTransaction transaction)
    {
        var condition = folderId.HasValue ? "folder_id = @folder_id" : "folder_id IS NULL";
        using var command = new SqliteCommand(
            $"select name from {TABLE_NAME} where {condition}", connection, transaction);
        if (folderId.HasValue)
            command.Parameters.AddWithValue("@folder_id", folderId.Value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            yield return reader.GetString(0);
    }

    public bool RemoveFolder(string name)
    {
        const string sql = $"delete from {TABLE_NAME_FOLDER} where name = @name";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@name", name);
        return command.ExecuteNonQuery() > 0;
    }

    public bool RemoveFolderById(long folderId)
    {
        const string sql = $"delete from {TABLE_NAME_FOLDER} where id = @id";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@id", folderId);
        return command.ExecuteNonQuery() > 0;
    }

    public bool UpdateFolderById(long id, string newName = null, long? orderNum = null)
    {
        if (string.IsNullOrEmpty(newName) && orderNum == null) return false;

        var sets = new List<string>();
        if (!string.IsNullOrEmpty(newName))
            sets.Add("name = @name");
        if (orderNum != null)
            sets.Add("order_num = @order_num");
        sets.Add("update_time = @update_time");

        var setString = string.Join(", ", sets);
        var sql = $"update {TABLE_NAME_FOLDER} set {setString} where id = @id";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);

        if (!string.IsNullOrEmpty(newName))
            command.Parameters.AddWithValue("@name", newName);
        if (orderNum != null)
            command.Parameters.AddWithValue("@order_num", orderNum);
        command.Parameters.AddWithValue("@update_time", DateTimeUtil.TrimMilliseconds(DateTime.Now));
        command.Parameters.AddWithValue("@id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public List<FolderModel> ListFolders(string name = null)
    {
        var isEmptyQuery = string.IsNullOrEmpty(name);
        var sql = isEmptyQuery
            ? $"{FolderQueryAllSql}"
            : $"{FolderQueryAllSql} where {LikeCondition("name", "@name")}";

        sql = $"{sql} order by order_num";

        InnerLogger.Logger.Debug($"ListFolders. sql = {sql}, name = {name}");

        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);
        if (!isEmptyQuery)
            command.Parameters.AddWithValue("@name", LikePattern.Contains(name));

        var folders = new List<FolderModel>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            folders.Add(_readFolderModel(reader));
        return folders;
    }

    public long? GetFolderUpOrderNum(long id, long orderNum)
    {
        const string sql =
            $"select order_num - 1 from {TABLE_NAME_FOLDER} where order_num < @order_num order by order_num desc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@order_num", orderNum);

        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt64(0) : null;
    }

    public long? GetFolderDownOrderNum(long id, long orderNum)
    {
        const string sql =
            $"select order_num + 1 from {TABLE_NAME_FOLDER} where order_num > @order_num order by order_num asc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@order_num", orderNum);

        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt64(0) : null;
    }

    public long? GetFolderMinOrderNum(long id)
    {
        const string sql = $"{FolderQueryAllSql} order by order_num asc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);

        using var reader = command.ExecuteReader();
        var folder = reader.Read() ? _readFolderModel(reader) : null;
        if (folder == null) return null;
        if (id == folder.Id) return null; // same 
        return folder.OrderNum - 1;
    }

    public long? GetFolderMaxOrderNum(long id)
    {
        const string sql = $"{FolderQueryAllSql} order by order_num desc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);

        using var reader = command.ExecuteReader();
        var folder = reader.Read() ? _readFolderModel(reader) : null;
        if (folder == null) return null;
        if (id == folder.Id) return null; // same 
        return folder.OrderNum + 1;
    }

    public void CleanFolders()
    {
        const string sql = $"delete from {TABLE_NAME_FOLDER}";
        using var connection = OpenConnection();
        using var command = new SqliteCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    public long? GetSnippetUpOrderNum(long id, long orderNum, long? folderId = null)
    {
        var folderWhere = "";
        if (folderId != null)
            folderWhere = "folder_id = @folder_id and";
        var sql =
            $"select order_num - 1 from {TABLE_NAME} where {folderWhere} order_num < @order_num order by order_num desc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@order_num", orderNum);
        if (folderId != null)
            command.Parameters.AddWithValue("@folder_id", folderId);

        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt64(0) : null;
    }

    public long? GetSnippetDownOrderNum(long id, long orderNum, long? folderId = null)
    {
        var folderWhere = "";
        if (folderId != null)
            folderWhere = "folder_id = @folder_id and";
        var sql =
            $"select order_num + 1 from {TABLE_NAME} where {folderWhere} order_num > @order_num order by order_num asc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);
        command.Parameters.AddWithValue("@order_num", orderNum);
        if (folderId != null)
            command.Parameters.AddWithValue("@folder_id", folderId);


        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt64(0) : null;
    }

    public long? GetSnippetMinOrderNum(long id)
    {
        const string sql = $"{QueryAllSql} order by s.order_num asc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);

        using var reader = command.ExecuteReader();
        var snippet = reader.Read() ? _readSnippetModel(reader) : null;
        if (snippet == null) return null;
        if (id == snippet.Id) return null;
        return snippet.OrderNum - 1;
    }

    public long? GetSnippetMaxOrderNum(long id)
    {
        const string sql = $"{QueryAllSql} order by s.order_num desc limit 1";
        using var connection = OpenConnection();

        using var command = new SqliteCommand(sql, connection);

        using var reader = command.ExecuteReader();
        var snippet = reader.Read() ? _readSnippetModel(reader) : null;
        if (snippet == null) return null;
        if (id == snippet.Id) return null;
        return snippet.OrderNum + 1;
    }


    private FolderModel _readFolderModel(SqliteDataReader reader)
    {
        return new FolderModel
        {
            Id = reader.GetInt64(0),
            Name = reader.GetString(1),
            OrderNum = reader.GetInt64(2),
            CreateTime = reader.GetDateTime(3),
            UpdateTime = reader.GetDateTime(4)
        };
    }
}
