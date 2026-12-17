using UmbralBridge.Companion.Mqtt;
using UmbralBridge.Companion.Runtime;

namespace UmbralBridge.Companion.Tests;

public class MqttTopicGateTests
{
    private const string ServiceCommands = "umbral.bridge/system/abc/cmd";
    private const string UpdateInstall = "umbral.bridge/update/abc/install";
    private const string IntegrationInfo = "umbral.bridge/integration/abc";

    [Theory]
    [InlineData(ServiceCommands, true)]
    [InlineData(UpdateInstall, true)]
    [InlineData("umbral.bridge/buttons/abc/cmd", false)]          // the tray app's commands
    [InlineData("umbral.bridge/notifications/abc", false)]
    [InlineData("umbral.bridge/media_player/abc/cmd", false)]
    [InlineData(IntegrationInfo, false)]
    [InlineData("umbral.bridge/system/other/cmd", false)]         // another PC's service
    public void The_service_acts_on_its_own_two_topics_whatever_the_broker_sends(string topic, bool acted)
    {
        Assert.Equal(acted, MqttTopicGate.IsForRole(CompanionRuntimeRole.Service, topic, ServiceCommands, UpdateInstall));
    }

    [Theory]
    [InlineData("umbral.bridge/buttons/abc/cmd", true)]
    [InlineData("umbral.bridge/notifications/abc", true)]
    [InlineData(UpdateInstall, true)]
    [InlineData(IntegrationInfo, true)]
    [InlineData(ServiceCommands, false)]                       // run as the service's, they would skip the tray app's switches
    public void The_tray_app_does_not_act_on_the_services_commands(string topic, bool acted)
    {
        Assert.Equal(acted, MqttTopicGate.IsForRole(CompanionRuntimeRole.App, topic, ServiceCommands, UpdateInstall));
    }

    [Theory]
    [InlineData(ServiceCommands, true, true)]                  // a shutdown kept by the broker, at every start
    [InlineData("umbral.bridge/buttons/abc/cmd", true, true)]
    [InlineData(UpdateInstall, true, true)]
    [InlineData(ServiceCommands, false, false)]
    [InlineData(IntegrationInfo, true, false)]                 // retained on purpose
    public void A_message_the_broker_kept_is_not_acted_on_again(string topic, bool retained, bool ignored)
    {
        Assert.Equal(ignored, MqttTopicGate.IsReplay(topic, retained, IntegrationInfo));
    }
}
