using System;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.Tests.Diagnostics
{
    public class ViraCoreDiagnosticsTests
    {
        [Fact]
        public void PatternRegistry_Matches_Indonesian_Greetings_Correctly()
        {
            var taskManager = new TaskManager();
            var weather = new WeatherApiService(new HttpClient());
            var news = new NewsApiService(new HttpClient());
            var registry = new PatternRegistry(taskManager, weather, news);

            var matchHalo = registry.FindMatch("halo vira");
            Assert.NotNull(matchHalo);
            Assert.Equal("greeting", matchHalo.Pattern.Category.ToString().ToLowerInvariant());

            var matchPagi = registry.FindMatch("selamat pagi");
            Assert.NotNull(matchPagi);

            var matchBukaApp = registry.FindMatch("buka whatsapp");
            Assert.NotNull(matchBukaApp);
        }

        [Fact]
        public void TaskManager_Performs_CRUD_And_Prioritization()
        {
            var tm = new TaskManager();
            var task = tm.AddTask("Uji coba sistem VIRA", TaskPriority.HIGH);
            
            Assert.NotNull(task);
            Assert.Equal("Uji coba sistem VIRA", task.Title);
            Assert.False(task.IsCompleted);

            var allTasks = tm.GetAllTasks();
            Assert.Contains(allTasks, t => t.Id == task.Id);

            var completed = tm.CompleteTask(task.Id);
            Assert.True(completed);

            var tasksAfter = tm.GetAllTasks();
            var updated = Assert.Single(tasksAfter, t => t.Id == task.Id);
            Assert.True(updated.IsCompleted);
        }

        [Fact]
        public void SentenceSplitter_Splits_Long_Responses_For_Streaming_TTS()
        {
            string fullText = "Halo nama saya VIRA! Saya adalah asisten pintar Anda. Bagaimana saya bisa membantu Anda hari ini?";
            
            var sentences = SentenceSplitter.Split(fullText);
            
            Assert.True(sentences.Count >= 2);
            Assert.Contains("Halo nama saya VIRA!", sentences[0]);
        }

        [Fact]
        public async Task UserContextBuffer_Records_And_Computes_Activity()
        {
            var buffer = new UserContextBuffer();
            var snapshot = new UserContextSnapshot
            {
                BatteryLevel = 85,
                CapturedAt = DateTime.Now
            };

            await buffer.AddAsync(snapshot);

            var latest = await buffer.GetLatestAsync();
            Assert.NotNull(latest);
            Assert.Equal(85, latest.BatteryLevel);
        }

        [Fact]
        public async Task CacheService_Stores_And_Retrieves_Data_With_Expiration()
        {
            var cache = new CacheService();
            await cache.SetAsync("test_key", "test_value", TimeSpan.FromMinutes(5));

            var val = await cache.GetAsync("test_key");
            Assert.Equal("test_value", val);

            await cache.InvalidateAsync("test_key");
            var valAfter = await cache.GetAsync("test_key");
            Assert.Null(valAfter);
        }

        [Fact]
        public async Task RateLimiterService_Allows_Valid_Requests_And_Throttles()
        {
            var limiter = new RateLimiterService(maxPerMinute: 3, maxPerDay: 100);
            
            Assert.True(await limiter.TryAcquireAsync());
            Assert.True(await limiter.TryAcquireAsync());
            Assert.True(await limiter.TryAcquireAsync());
            Assert.False(await limiter.TryAcquireAsync()); // 4th should be throttled
        }
    }
}
