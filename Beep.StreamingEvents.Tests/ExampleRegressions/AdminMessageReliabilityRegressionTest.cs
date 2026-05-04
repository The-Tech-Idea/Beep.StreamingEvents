using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Extensions.Logging;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

public sealed class AdminMessageReliabilityRegressionTest
{
    [Fact]
    public async System.Threading.Tasks.Task GetMessagesAsync_AppliesHeaderAndTimeFilters_AndReturnsPagedDtos()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);

        await storage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "ignore",
            Value = Encoding.UTF8.GetBytes("{\"status\":\"ignored\"}"),
            Headers = new Dictionary<string, string>
            {
                ["trace-id"] = "skip-me",
                ["content-type"] = "application/json",
            },
            Timestamp = new DateTime(2026, 4, 12, 10, 0, 0, DateTimeKind.Utc),
            EventType = "sample.event",
            EventId = "msg-1",
        });

        await storage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "order-1",
            Value = Encoding.UTF8.GetBytes("{\"status\":\"created\"}"),
            Headers = new Dictionary<string, string>
            {
                ["trace-id"] = "trace-123",
                ["content-type"] = "application/json",
            },
            Timestamp = new DateTime(2026, 4, 12, 11, 0, 0, DateTimeKind.Utc),
            EventType = "sample.event",
            EventId = "msg-2",
        });

        var service = CreateService(storage);
        var response = await service.GetMessagesAsync("orders", new MessageFilterViewModel
        {
            PageSize = 10,
            HeaderFilter = "trace-123",
            FromTimestamp = new DateTimeOffset(2026, 4, 12, 10, 30, 0, TimeSpan.Zero),
            ToTimestamp = new DateTimeOffset(2026, 4, 12, 11, 30, 0, TimeSpan.Zero),
        });

        Assert.True(response.IsSuccess);
        var page = Assert.IsType<PagedResult<MessageDto>>(response.Value);
        var message = Assert.Single(page.Items);
        Assert.Equal("order-1", message.Key);
        Assert.Equal("json", message.ValueEncoding);
        Assert.Equal("{\"status\":\"created\"}", message.Value);
        Assert.Equal(20, message.SizeBytes);
    }

    [Fact]
    public async System.Threading.Tasks.Task ProduceMessageAsync_DecodesBase64Payload_AndPersistsBinaryHeaders()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        await storage.CreateTopicAsync("binary-orders", 1, TopicStorageConfig.Default);

        var service = CreateService(storage);
        var response = await service.ProduceMessageAsync(new ProduceMessageViewModel
        {
            Topic = "binary-orders",
            Value = "AQIDBA==",
            ValueEncoding = "base64",
        });

        Assert.True(response.IsSuccess);

        var stored = await storage.ReadAsync("binary-orders", 0, 0, 10);
        var message = Assert.Single(stored);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, message.Value);
        Assert.Equal("application/octet-stream", message.Headers["content-type"]);
        Assert.Equal("base64", message.Headers["content-transfer-encoding"]);
    }

    private static StreamingAdminMessageService CreateService(IStreamStorageProvider storage)
        => new(
            storage,
            Substitute.For<IDlqReprocessor>(),
            Substitute.For<IOutboxStore>(),
            Substitute.For<ILogger<StreamingAdminService>>());
}

