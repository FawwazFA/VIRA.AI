using Xunit;
using VIRA.Shared.Services;
using VIRA.Shared.Models;
using VIRA.Shared.ViewModels;

namespace VIRA.Shared.Tests;

/// <summary>
/// Integration tests for VIRA
/// Tests end-to-end flows, database persistence, and system integration
/// </summary>
public class IntegrationTests
{
    private readonly TaskManager _taskManager;
    private readonly PreferencesService _preferencesService;

    public IntegrationTests()
    {
        _taskManager = new TaskManager();
        _preferencesService = new PreferencesService();
    }

    #region End-to-End Message Flow Tests

    [Fact]
    public async Task EndToEnd_UserSendsMessage_ReceivesResponse()
    {
        // Arrange
        var weatherService = new WeatherApiService();
        var newsService = new NewsApiService();
        var ruleBasedProcessor = new RuleBasedProcessor(_taskManager, weatherService, newsService);
        var hybridProcessor = new HybridMessageProcessor(ruleBasedProcessor, _preferencesService);
        var viewModel = new MainChatViewModel(hybridProcessor, _taskManager);
        
        string userMessage = "tambah task beli susu";

        // Act
        await viewModel.SendMessageAsync(userMessage);

        // Assert
        Assert.True(viewModel.Messages.Count >= 2);
        Assert.Contains(viewModel.Messages, m => m.IsUser && m.Content == userMessage);
        Assert.Contains(viewModel.Messages, m => !m.IsUser);
    }

    [Fact]
    public async Task EndToEnd_TaskCreation_FromVoiceCommand()
    {
        // Arrange
        var weatherService = new WeatherApiService();
        var newsService = new NewsApiService();
        var ruleBasedProcessor = new RuleBasedProcessor(_taskManager, weatherService, newsService);
        var hybridProcessor = new HybridMessageProcessor(ruleBasedProcessor, _preferencesService);
        
        string voiceCommand = "tambah task panggil dokter";
        var context = CreateTestContext();

        // Act
        var result = await hybridProcessor.ProcessMessageAsync(voiceCommand, context);

        // Assert
        Assert.NotNull(result);
        Assert.Contains("task", result.Response.ToLower());
    }

    [Fact]
    public async Task EndToEnd_MultipleMessages_MaintainContext()
    {
        // Arrange
        var weatherService = new WeatherApiService();
        var newsService = new NewsApiService();
        var ruleBasedProcessor = new RuleBasedProcessor(_taskManager, weatherService, newsService);
        var hybridProcessor = new HybridMessageProcessor(ruleBasedProcessor, _preferencesService);
        var viewModel = new MainChatViewModel(hybridProcessor, _taskManager);

        // Act
        await viewModel.SendMessageAsync("halo");
        await viewModel.SendMessageAsync("tambah task beli susu");
        await viewModel.SendMessageAsync("daftar task");

        // Assert
        Assert.True(viewModel.Messages.Count >= 6);
    }

    #endregion

    #region Database Persistence Tests

    [Fact]
    public async Task Database_TaskPersistence_AcrossRestarts()
    {
        // Arrange
        string taskDescription = "Persistent task";
        
        // Act
        var task = await _taskManager.AddTaskAsync(taskDescription);
        var taskId = task.Id;

        var newTaskManager = new TaskManager();
        var retrievedTask = await newTaskManager.GetTaskByIdAsync(taskId);

        // Assert
        Assert.NotNull(retrievedTask);
        Assert.Equal(taskDescription, retrievedTask.Description);
    }

    [Fact]
    public async Task Database_TaskCompletion_Persists()
    {
        // Arrange
        var task = await _taskManager.AddTaskAsync("Task to complete");
        
        // Act
        await _taskManager.CompleteTaskAsync(task.Id);

        var newTaskManager = new TaskManager();
        var retrievedTask = await newTaskManager.GetTaskByIdAsync(task.Id);

        // Assert
        Assert.NotNull(retrievedTask);
        Assert.True(retrievedTask.IsCompleted);
        Assert.NotNull(retrievedTask.CompletedAt);
    }

    [Fact]
    public async Task Database_PreferencesPersist()
    {
        // Arrange
        string key = "test_preference";
        string value = "test_value";

        // Act
        _preferencesService.SetPreference(key, value);
        
        var newPreferencesService = new PreferencesService();
        var retrieved = newPreferencesService.GetPreference(key);

        // Assert
        Assert.Equal(value, retrieved);
    }

    #endregion

    #region Permission Request Flow Tests

    [Fact]
    public void PermissionFlow_ContactsPermission_Required()
    {
        // Arrange
        var handler = new SendWhatsAppHandler();

        // Act
        var permissions = handler.GetRequiredPermissions();

        // Assert
        Assert.Contains("android.permission.READ_CONTACTS", permissions);
    }

    [Fact]
    public void PermissionFlow_CallPermission_Required()
    {
        // Arrange
        var handler = new MakeCallHandler();

        // Act
        var permissions = handler.GetRequiredPermissions();

        // Assert
        Assert.Contains("android.permission.READ_CONTACTS", permissions);
        Assert.Contains("android.permission.CALL_PHONE", permissions);
    }

    #endregion

    #region Helper Methods

    private ConversationContext CreateTestContext()
    {
        return new ConversationContext
        {
            UserId = "test_user",
            SessionId = Guid.NewGuid().ToString(),
            Timestamp = DateTime.UtcNow,
            UserName = "Test User",
            Location = "Jakarta",
            DeviceInfo = "Test Device"
        };
    }

    private class Contact
    {
        public string Name { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
    }

    #endregion
}
