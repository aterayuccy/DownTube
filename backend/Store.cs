using MySqlConnector;
using System.Data.Common;
using System.Text.Json;


namespace CaptionExtracter;

public sealed class Store(IConfiguration config)
{
    private bool Postgres => Database.IsPostgres(config);
    private DbConnection Connection() => Database.Connect(config);

    public async Task CheckReady(CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command("SELECT username FROM users LIMIT 0; SELECT category_id FROM saved_subtitles LIMIT 0; SELECT id FROM subtitle_categories LIMIT 0;", db);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task Init(CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = db.CreateCommand();
        if (Postgres) { await InitPostgres(cmd, ct); return; }
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS users (
              id CHAR(32) PRIMARY KEY, email VARCHAR(254) NOT NULL UNIQUE,
              name VARCHAR(60) NOT NULL, password_hash TEXT NOT NULL
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            CREATE TABLE IF NOT EXISTS saved_subtitles (
              id CHAR(32) PRIMARY KEY, user_id CHAR(32) NOT NULL,
              video_id CHAR(11) NOT NULL, language VARCHAR(30) NOT NULL,
              title TEXT NOT NULL, captions JSON NOT NULL, created_at DATETIME(6) NOT NULL,
              FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE,
              UNIQUE KEY ix_subtitle_source(user_id, video_id, language)
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """;
        await cmd.ExecuteNonQueryAsync(ct);
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS subtitle_categories (
              id CHAR(32) PRIMARY KEY, user_id CHAR(32) NOT NULL, name VARCHAR(40) NOT NULL,
              FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE,
              UNIQUE KEY ix_category_name(user_id,name)
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """;
        await cmd.ExecuteNonQueryAsync(ct);
        cmd.CommandText = "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name='saved_subtitles' AND column_name='category_id'";
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 0)
        {
            cmd.CommandText = "ALTER TABLE saved_subtitles ADD COLUMN category_id CHAR(32) NULL, ADD CONSTRAINT fk_subtitle_category FOREIGN KEY (category_id) REFERENCES subtitle_categories(id) ON DELETE SET NULL";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        cmd.CommandText = "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name='users' AND column_name='username'";
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 0)
        {
            cmd.CommandText = "ALTER TABLE users ADD COLUMN username VARCHAR(60) NULL, ADD UNIQUE INDEX ix_username(username)";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        // Preserve existing accounts and notes; duplicate legacy names receive a stable ID suffix.
        cmd.CommandText = "SELECT id,name FROM users WHERE username IS NULL ORDER BY id";
        var legacy = new List<(string Id, string Name)>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) legacy.Add((reader.GetString(0), reader.GetString(1).Trim()));
        foreach (var (id, name) in legacy)
        {
            var candidate = string.IsNullOrWhiteSpace(name) ? "user_" + id : name;
            cmd.CommandText = "UPDATE users SET username=@username WHERE id=@id AND username IS NULL";
            cmd.Parameters.Clear();
            cmd.AddValue("@id", id);
            cmd.AddValue("@username", candidate);
            try { await cmd.ExecuteNonQueryAsync(ct); }
            catch (DbException e) when (Database.IsDuplicate(e))
            {
                cmd.Parameters["@username"].Value = candidate[..Math.Min(candidate.Length, 26)] + "_" + id;
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private static async Task InitPostgres(DbCommand cmd, CancellationToken ct)
    {
        cmd.CommandText="""
            CREATE TABLE IF NOT EXISTS users (
              id VARCHAR(32) PRIMARY KEY, email VARCHAR(254) NOT NULL UNIQUE,
              name VARCHAR(60) NOT NULL, password_hash TEXT NOT NULL, username VARCHAR(60) NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ix_username_lower ON users(LOWER(username));
            CREATE TABLE IF NOT EXISTS subtitle_categories (
              id VARCHAR(32) PRIMARY KEY, user_id VARCHAR(32) NOT NULL REFERENCES users(id) ON DELETE CASCADE,
              name VARCHAR(40) NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ix_category_name_lower ON subtitle_categories(user_id,LOWER(name));
            CREATE TABLE IF NOT EXISTS saved_subtitles (
              id VARCHAR(32) PRIMARY KEY, user_id VARCHAR(32) NOT NULL REFERENCES users(id) ON DELETE CASCADE,
              video_id VARCHAR(11) NOT NULL, language VARCHAR(30) NOT NULL,
              title TEXT NOT NULL, captions JSONB NOT NULL, created_at TIMESTAMPTZ NOT NULL,
              category_id VARCHAR(32) NULL REFERENCES subtitle_categories(id) ON DELETE SET NULL,
              UNIQUE(user_id,video_id,language)
            );
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<Account?> Find(string email, CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command("SELECT id,email,username,password_hash FROM users WHERE LOWER(username)=LOWER(@email)", db);
        cmd.AddValue("@email", email);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)) : null;
    }

    public async Task Add(Account user, CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command("INSERT INTO users(id,email,name,password_hash,username) VALUES(@id,@email,@name,@hash,@name)", db);
        cmd.AddValue("@id", user.Id);
        cmd.AddValue("@email", user.Email);
        cmd.AddValue("@name", user.Name);
        cmd.AddValue("@hash", user.PasswordHash);
        try { await cmd.ExecuteNonQueryAsync(ct); }
        catch (DbException e) when (Database.IsDuplicate(e)) { throw new AppError(409, "此使用者名稱已有人使用，請換一個名稱或登入。"); }
    }

    public async Task<string> SaveSubtitle(string owner, SavedSubtitle subtitle, CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command(Postgres ? """
            INSERT INTO saved_subtitles(id,user_id,video_id,language,title,captions,created_at)
            VALUES(@id,@owner,@video,@language,@title,CAST(@captions AS jsonb),@date)
            ON CONFLICT(user_id,video_id,language) DO UPDATE SET title=EXCLUDED.title,captions=EXCLUDED.captions
            RETURNING id;
            """ : """
            INSERT INTO saved_subtitles(id,user_id,video_id,language,title,captions,created_at)
            VALUES(@id,@owner,@video,@language,@title,@captions,@date)
            ON DUPLICATE KEY UPDATE title=@title,captions=@captions;
            SELECT id FROM saved_subtitles WHERE user_id=@owner AND video_id=@video AND language=@language;
            """, db);
        cmd.AddValue("@id", subtitle.Id);
        cmd.AddValue("@owner", owner);
        cmd.AddValue("@video", subtitle.VideoId);
        cmd.AddValue("@language", subtitle.SourceLanguage);
        cmd.AddValue("@title", subtitle.Title);
        cmd.AddValue("@captions", JsonSerializer.Serialize(subtitle.Captions));
        cmd.AddValue("@date", subtitle.CreatedAt);
        return (string)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<object[]> ListSubtitles(string owner, CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command("SELECT id,title,language,created_at,category_id FROM saved_subtitles WHERE user_id=@owner ORDER BY created_at DESC", db);
        cmd.AddValue("@owner", owner);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<object>();
        while (await reader.ReadAsync(ct)) rows.Add(new { id=reader.GetString(0), title=reader.GetString(1), sourceLanguage=reader.GetString(2), createdAt=DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc), categoryId=reader.IsDBNull(4) ? null : reader.GetString(4) });
        return rows.ToArray();
    }

    public async Task<SavedSubtitle?> GetSubtitle(string owner, string id, CancellationToken ct)
    {
        await using var db = Connection();
        await db.OpenAsync(ct);
        await using var cmd = Database.Command("SELECT video_id,title,language,captions,created_at,category_id FROM saved_subtitles WHERE user_id=@owner AND id=@id", db);
        cmd.AddValue("@owner", owner);
        cmd.AddValue("@id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(id,reader.GetString(0),reader.GetString(1),reader.GetString(2),JsonSerializer.Deserialize<Caption[]>(reader.GetString(3))!,DateTime.SpecifyKind(reader.GetDateTime(4),DateTimeKind.Utc),reader.IsDBNull(5) ? null : reader.GetString(5)) : null;
    }

    public async Task<SubtitleCategory[]> ListCategories(string owner, CancellationToken ct)
    {
        await using var db=Connection(); await db.OpenAsync(ct);
        await using var cmd=Database.Command("SELECT id,name FROM subtitle_categories WHERE user_id=@owner ORDER BY name,id",db);
        cmd.AddValue("@owner",owner);
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        var items=new List<SubtitleCategory>();
        while(await reader.ReadAsync(ct)) items.Add(new(reader.GetString(0),reader.GetString(1)));
        return items.ToArray();
    }

    public async Task<SubtitleCategory> PutCategory(string owner, string? id, string? name, CancellationToken ct)
    {
        name=name?.Trim();
        if(string.IsNullOrEmpty(name) || name.Length>40 || name.Any(char.IsControl) || name is "全部收藏" or "未分類")
            throw new AppError(400,"分類名稱需為 1–40 個字元，且不可使用「全部收藏」或「未分類」。");
        var creating=id is null;
        id ??= Guid.NewGuid().ToString("N");
        await using var db=Connection(); await db.OpenAsync(ct);
        await using var cmd=Database.Command(creating ? "INSERT INTO subtitle_categories(id,user_id,name) VALUES(@id,@owner,@name)" : "UPDATE subtitle_categories SET name=@name WHERE id=@id AND user_id=@owner",db);
        cmd.AddValue("@id",id); cmd.AddValue("@owner",owner); cmd.AddValue("@name",name);
        try { if(await cmd.ExecuteNonQueryAsync(ct)==0) throw new AppError(404,"找不到這個分類，請重新整理收藏。"); }
        catch(DbException e) when(Database.IsDuplicate(e)) { throw new AppError(409,"已有同名分類，請使用其他名稱。"); }
        return new(id,name);
    }

    public async Task DeleteCategory(string owner, string id, CancellationToken ct)
    {
        await using var db=Connection(); await db.OpenAsync(ct);
        await using var cmd=Database.Command("DELETE FROM subtitle_categories WHERE id=@id AND user_id=@owner",db);
        cmd.AddValue("@id",id);cmd.AddValue("@owner",owner);
        if(await cmd.ExecuteNonQueryAsync(ct)==0) throw new AppError(404,"找不到這個分類，請重新整理收藏。");
    }

    public async Task AssignCategory(string owner, string id, string? categoryId, CancellationToken ct)
    {
        await using var db=Connection(); await db.OpenAsync(ct);
        await using var cmd=Database.Command("""
            UPDATE saved_subtitles SET category_id=@category
            WHERE id=@id AND user_id=@owner
              AND (@category IS NULL OR EXISTS (SELECT 1 FROM subtitle_categories WHERE id=@category AND user_id=@owner))
            """,db);
        cmd.AddValue("@id",id);cmd.AddValue("@owner",owner);cmd.AddValue("@category",categoryId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0) throw new AppError(404,"找不到這份字幕或分類，請重新整理收藏。");
    }
}


