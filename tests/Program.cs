using CaptionExtracter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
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
Check(VideoService.DescribeFailure(new Exception("Sign in to confirm you’re not a bot")).Code == "youtube_bot_check", "Identify upstream bot verification");
Check(VideoService.DescribeFailure(new HttpRequestException("upstream", null, HttpStatusCode.TooManyRequests)).Code == "youtube_rate_limit", "Distinguish upstream rate limit from local quota");
Check(!VideoService.DescribeFailure(new Exception("secret upstream URL")).Message.Contains("secret"), "Do not expose upstream error details");
if (args.Contains("--youtube"))
{
    using var log = Microsoft.Extensions.Logging.LoggerFactory.Create(b => Microsoft.Extensions.Logging.ConsoleLoggerExtensions.AddConsole(b));
    var videos = new VideoService(log.CreateLogger<VideoService>());
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
    var video = await videos.Inspect("https://www.youtube.com/watch?v=Y-lawBXkuJI", timeout.Token);
    Console.WriteLine($"Video {video.Id}: {video.Tracks.Length} subtitle tracks");
    if(video.Tracks.Length>0) {
        var captions=await videos.Captions(video.Id,video.Tracks[0].Code,timeout.Token);
        Console.WriteLine($"Read {captions.Captions.Length} captions ({video.Tracks[0].Code})");
    }
}
if (args.Contains("--subtitles")) await SubtitleChecks.Run();


