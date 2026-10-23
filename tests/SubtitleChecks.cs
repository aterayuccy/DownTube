using CaptionExtracter;
using Microsoft.Extensions.Configuration;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

static class SubtitleChecks
{
    public static async Task Run()
    {
        var config = new ConfigurationBuilder().AddJsonFile(Path.GetFullPath("backend/appsettings.Development.json"), optional:true).AddEnvironmentVariables().Build();
        var store = new Store(config);
        var created = new List<string>();
        using var a = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new(Environment.GetEnvironmentVariable("CHECKS_BASE_URL") ?? "http://127.0.0.1:5080") };
        using var b = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = a.BaseAddress };
        void Assert(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + message); }
        try
        {
            foreach(var client in new[] {a,b})
            {
                client.DefaultRequestHeaders.Add("X-Caption-Request","1");
                var response = await client.PostAsJsonAsync("/api/auth/register",new {username="subtitle_check_"+Guid.NewGuid().ToString("N"), password=Guid.NewGuid().ToString("N")});
                response.EnsureSuccessStatusCode();
                created.Add((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
            }
            var data = new SavedSubtitle(Guid.NewGuid().ToString("N"),"F7WEN5wOGZs","Subtitle test","zh-TW",[new(9.5,2.25,"字幕測試")],DateTime.UtcNow);
            var id = await store.SaveSubtitle(created[0],data,default);
            var duplicate = await store.SaveSubtitle(created[0],data with {Id=Guid.NewGuid().ToString("N")},default);
            Assert(id == duplicate,"Repeated save keeps one collection entry");
            var loaded=await a.GetFromJsonAsync<SavedSubtitle>("/api/subtitles/"+id);
            Assert(loaded!.Captions.SequenceEqual(data.Captions) && loaded.SourceLanguage==data.SourceLanguage,"Saved subtitles retain exact text, language and timestamps");
            Assert((await a.GetFromJsonAsync<JsonElement[]>("/api/subtitles"))!.Length==1,"Owner sees saved collection");
            Assert((await b.GetFromJsonAsync<JsonElement[]>("/api/subtitles"))!.Length==0,"Other account cannot list owner's collection");
            Assert((await b.GetAsync("/api/subtitles/"+id)).StatusCode==HttpStatusCode.NotFound,"Other account cannot read owner's subtitle");
            Assert((await b.PostAsJsonAsync("/api/subtitles",new {draftId=id})).StatusCode==HttpStatusCode.NotFound,"Saving requires an owned server draft");
            Assert(loaded.CategoryId is null,"Existing subtitles start uncategorized");
            var categoryResponse=await a.PostAsJsonAsync("/api/categories",new {name="程式學習"});categoryResponse.EnsureSuccessStatusCode();
            var category=(await categoryResponse.Content.ReadFromJsonAsync<SubtitleCategory>())!;
            Assert((await b.GetFromJsonAsync<SubtitleCategory[]>("/api/categories"))!.Length==0,"Categories are owner-private");
            Assert((await a.PostAsJsonAsync("/api/categories",new {name=" 程式學習 "})).StatusCode==HttpStatusCode.Conflict,"Duplicate category rejected");
            Assert((await a.PostAsJsonAsync("/api/categories",new {name="未分類"})).StatusCode==HttpStatusCode.BadRequest,"Reserved category rejected");
            Assert((await a.PutAsJsonAsync($"/api/subtitles/{id}/category",new {categoryId=category.Id})).IsSuccessStatusCode,"Assign category");
            Assert((await a.GetFromJsonAsync<SavedSubtitle>("/api/subtitles/"+id))!.CategoryId==category.Id,"Category persists on reopen");
            await store.SaveSubtitle(created[0],data with {Id=Guid.NewGuid().ToString("N")},default);
            Assert((await a.GetFromJsonAsync<SavedSubtitle>("/api/subtitles/"+id))!.CategoryId==category.Id,"Repeated save preserves category");
            var secondId=await store.SaveSubtitle(created[1],data with {Id=Guid.NewGuid().ToString("N")},default);
            Assert((await b.PutAsJsonAsync($"/api/subtitles/{secondId}/category",new {categoryId=category.Id})).StatusCode==HttpStatusCode.NotFound,"Cannot use another owner's category");
            Assert((await b.PutAsJsonAsync($"/api/subtitles/{id}/category",new {categoryId=(string?)null})).StatusCode==HttpStatusCode.NotFound,"Cannot move another owner's subtitle");
            Assert((await b.PutAsJsonAsync($"/api/categories/{category.Id}",new {name="Changed"})).StatusCode==HttpStatusCode.NotFound,"Cannot rename another owner's category");
            Assert((await b.DeleteAsync($"/api/categories/{category.Id}")).StatusCode==HttpStatusCode.NotFound,"Cannot delete another owner's category");
            Assert((await a.PutAsJsonAsync($"/api/categories/{category.Id}",new {name="學習筆記"})).IsSuccessStatusCode,"Rename category");
            Assert((await a.GetFromJsonAsync<SubtitleCategory[]>("/api/categories"))![0].Name=="學習筆記","Rename persists");
            Assert((await a.PutAsJsonAsync($"/api/subtitles/{id}/category",new {categoryId=(string?)null})).IsSuccessStatusCode,"Return to uncategorized");
            await a.PutAsJsonAsync($"/api/subtitles/{id}/category",new {categoryId=category.Id});
            Assert((await a.DeleteAsync($"/api/categories/{category.Id}")).IsSuccessStatusCode,"Delete category");
            var after=(await a.GetFromJsonAsync<SavedSubtitle>("/api/subtitles/"+id))!;
            Assert(after.CategoryId is null && after.Captions.SequenceEqual(data.Captions),"Deleting category preserves subtitle and removes category");
        }
        finally
        {
            await using var db=Database.Connect(config);await db.OpenAsync();
            foreach(var id in created) {await using var cmd=Database.Command("DELETE FROM users WHERE id=@id",db);cmd.AddValue("@id",id);await cmd.ExecuteNonQueryAsync();}
        }
    }
}



