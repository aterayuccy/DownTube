using CaptionExtracter;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text;
using System.Text.Json;

var passed = 0;
void Check(bool value, string name)
{
    if (!value) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    passed++;
}
void Rejected(Action action, string name)
{
    try { action(); } catch (AppError e) when (e.Status == 400) { Check(true, name); return; }
    throw new Exception("FAIL: " + name);
}
foreach (var url in new[] { "https://youtube.com/watch?v=dQw4w9WgXcQ", "https://youtu.be/dQw4w9WgXcQ?t=10", "https://www.youtube.com/shorts/dQw4w9WgXcQ" })
    Check(VideoService.ParseId(url) == "dQw4w9WgXcQ", "Accept known YouTube URL form: " + url);
foreach (var url in new[] { "https://youtube.com.evil.test/watch?v=dQw4w9WgXcQ", "http://127.0.0.1/private", "https://youtube.com@evil.test/watch?v=dQw4w9WgXcQ", "https://youtube.com:444/watch?v=dQw4w9WgXcQ", "https://youtu.be/invalid", "file:///etc/passwd" })
    Rejected(() => VideoService.ParseId(url), "Reject unsafe URL: " + url);
var pg = new Npgsql.NpgsqlConnectionStringBuilder(Database.PostgresConnectionString("postgresql://tester:p%40ss%3Aword@db.example.test/neondb?sslmode=require"));
Check(pg.Host=="db.example.test" && pg.Port==5432 && pg.Username=="tester" && pg.Password=="p@ss:word" && pg.Database=="neondb", "Parse PostgreSQL URI without losing escaped credentials");
Check(pg.SslMode==Npgsql.SslMode.VerifyFull && pg.MaxPoolSize==10, "Cloud database verifies TLS identity and limits connection pool");
Console.WriteLine($"{passed} checks passed.");
if (args.Contains("--subtitles")) await SubtitleChecks.Run();


