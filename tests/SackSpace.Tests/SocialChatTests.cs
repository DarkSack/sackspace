using System.Text.Json;
using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class SocialChatTests
{
    [Fact]
    public void A_source_event_batch_can_be_read_without_a_browser_or_remote_session()
    {
        var batch = SocialChat.Parse("""
            {"ok":true,"instanceId":"one","payload":{"cursor":4,"hasMore":false,"events":[
              {"id":3,"type":"navigation","data":{"phase":"loaded"}},
              {"id":4,"type":"message","at":"2026-11-06T22:00:00Z","data":{"type":"twitch","chatname":"Sack &amp; amigos","chatmessage":"Hola <img src='https://example.com/a' alt='Kappa'> <b>mundo</b> &lt;3"}}]}}
            """);
        Assert.NotNull(batch);
        var message = Assert.Single(batch.Messages);
        Assert.Equal("one:4", message.Key);
        Assert.Equal("Twitch", message.Platform);
        Assert.Equal("Sack & amigos", message.Author);
        Assert.Equal("Hola  Kappa  mundo <3", message.Text);
        Assert.Equal(4, batch.Cursor);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{bad")]
    [InlineData("{\"ok\":false}")]
    [InlineData("{\"ok\":true,\"instanceId\":\"x\",\"payload\":{\"cursor\":-1,\"events\":[]}}")]
    [InlineData("{\"ok\":true,\"instanceId\":\"x\",\"payload\":{\"cursor\":\"1\",\"events\":[]}}")]
    public void Malformed_batches_are_ignored(string json) => Assert.Null(SocialChat.Parse(json));

    [Fact]
    public void Script_content_is_removed_and_output_is_bounded()
    {
        var json = JsonSerializer.Serialize(new { ok=true, instanceId="a", payload=new { cursor=1, events=new[] {
            new { id=1, type="message", data=new { chatname="<script>secret()</script>Nombre", chatmessage="<style>body{}</style><script>run()</script>" + new string('x', 6000), type="kick" } }
        } } });
        var message = Assert.Single(SocialChat.Parse(json)!.Messages);
        Assert.Equal("Nombre", message.Author);
        Assert.Equal(4000, message.Text.Length);
        Assert.Equal("Kick", message.Platform);
    }

    [Fact]
    public void Invalid_event_ids_are_skipped_and_truncated_message_summaries_are_read()
    {
        var batch = SocialChat.Parse("""
            {"ok":true,"instanceId":"one","payload":{"cursor":3,"events":[
            {"id":"1","data":{"chatmessage":"bad id"}},
            {"id":2,"type":"navigation","data":{"summary":"not chat"}},
            {"id":3,"type":"message","data":{"truncated":true,"summary":"Mensaje largo resumido"}}]}}
            """);
        Assert.Equal("Mensaje largo resumido", Assert.Single(batch!.Messages).Text);
    }
}
