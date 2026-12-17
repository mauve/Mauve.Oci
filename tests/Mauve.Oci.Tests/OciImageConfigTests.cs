using System.Text;
using System.Text.Json;
using Mauve.Oci;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciImageConfigTests
{
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string OtherDigest = "sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    [DataRow(OciPlatform.LinuxAmd64, "amd64")]
    [DataRow(OciPlatform.LinuxArm64, "arm64")]
    public void Configuration_requires_the_requested_platform_and_retains_layer_order(OciPlatform platform, string architecture)
    {
        var json = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""{"os":"linux","architecture":"{{{architecture}}}","rootfs":{"type":"layers","diff_ids":["{{{Digest}}}","{{{OtherDigest}}}"]}}""");

        var config = OciImageConfig.Parse(json, platform, 2);

        Assert.AreEqual(platform, config.Platform);
        Assert.AreSequenceEqual([Digest, OtherDigest], config.DiffIds);
        var ids = Assert.IsInstanceOfType<IList<string>>(config.DiffIds);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => ids[0] = "changed");
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    [DataRow(/*lang=json,strict*/ """{"os":"windows","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]}}""")]
    [DataRow(/*lang=json,strict*/ """{"os":"linux","architecture":"amd64","rootfs":{"type":"layers","diff_ids":[]}}""")]
    [DataRow(/*lang=json,strict*/ """{"os":"linux","architecture":"arm64"}""")]
    [DataRow(/*lang=json,strict*/ """{"os":"linux","architecture":"arm64","rootfs":{"type":"other","diff_ids":[]}}""")]
    [DataRow(/*lang=json,strict*/ """{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[null]}}""")]
    public void Invalid_platform_or_layer_identities_are_rejected(string json) =>
        _ = Assert.ThrowsExactly<InvalidDataException>(() =>
            OciImageConfig.Parse(Encoding.UTF8.GetBytes(json), OciPlatform.LinuxArm64, 0));

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    [DataRow("null")]
    [DataRow("\"sha256:bad\"")]
    [DataRow("42")]
    public void Invalid_diff_id_is_rejected_when_layer_count_matches(string diffId)
    {
        var json = /*lang=json,strict*/ $$$"""{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[{{{diffId}}}]}}""";
        _ = Assert.ThrowsExactly<InvalidDataException>(() =>
            OciImageConfig.Parse(Encoding.UTF8.GetBytes(json), OciPlatform.LinuxArm64, 1));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    public void Runtime_environment_and_working_directory_are_retained_without_mutation()
    {
        const string Json = /*lang=json,strict*/ """{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]},"config":{"Env":["PATH=/bin","A=b=c"],"WorkingDir":"/work"}}""";
        var config = OciImageConfig.Parse(Encoding.UTF8.GetBytes(Json), OciPlatform.LinuxArm64, 0);

        Assert.AreSequenceEqual(["PATH=/bin", "A=b=c"], config.Environment);
        Assert.AreEqual("/work", config.WorkingDirectory);
        var environment = Assert.IsInstanceOfType<IList<string>>(config.Environment);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => environment[0] = "changed");
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow(/*lang=json,strict*/ """{"Env":null,"WorkingDir":null}""")]
    public void Absent_runtime_values_remain_empty(string runtime)
    {
        var json = /*lang=json,strict*/ $$$"""{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]},"config":{{{runtime}}}}""";
        var config = OciImageConfig.Parse(Encoding.UTF8.GetBytes(json), OciPlatform.LinuxArm64, 0);

        Assert.IsEmpty(config.Environment);
        Assert.AreEqual(string.Empty, config.WorkingDirectory);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    [DataRow("[]")]
    [DataRow(/*lang=json,strict*/ """{"Env":"PATH=/bin"}""")]
    [DataRow(/*lang=json,strict*/ """{"Env":[null]}""")]
    [DataRow(/*lang=json,strict*/ """{"Env":["bad\u0000value"]}""")]
    [DataRow(/*lang=json,strict*/ """{"WorkingDir":1}""")]
    [DataRow(/*lang=json,strict*/ """{"WorkingDir":"/bad\u0000path"}""")]
    public void Invalid_runtime_values_are_rejected(string runtime)
    {
        var json = /*lang=json,strict*/ $$$"""{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]},"config":{{{runtime}}}}""";
        _ = Assert.ThrowsExactly<InvalidDataException>(() =>
            OciImageConfig.Parse(Encoding.UTF8.GetBytes(json), OciPlatform.LinuxArm64, 0));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    public void Runtime_value_limits_are_enforced()
    {
        var overlongEnvironment = new string('a', 32769);
        var overlongWorkdir = new string('a', 4097);
        var excessiveEntries = string.Join(',', Enumerable.Repeat("\"a=b\"", 4097));
        foreach (var runtime in new[]
        {
            $$"""{"Env":["{{overlongEnvironment}}"]}""",
            $$"""{"WorkingDir":"{{overlongWorkdir}}"}""",
            $$"""{"Env":[{{excessiveEntries}}]}"""
        })
        {
            var json = /*lang=json,strict*/ $$$"""{"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]},"config":{{{runtime}}}}""";
            _ = Assert.ThrowsExactly<InvalidDataException>(() =>
                OciImageConfig.Parse(Encoding.UTF8.GetBytes(json), OciPlatform.LinuxArm64, 0));
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-002")]
    public void Duplicate_json_properties_and_invalid_layer_count_are_rejected()
    {
        const string Duplicate = /*lang=json,strict*/ """{"os":"linux","os":"windows","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[]}}""";
        _ = Assert.ThrowsExactly<JsonException>(() => OciImageConfig.Parse(
            Encoding.UTF8.GetBytes(Duplicate), OciPlatform.LinuxArm64, 0));
        var nested = Encoding.UTF8.GetBytes(new string('[', 33) + new string(']', 33));
        _ = Assert.Throws<JsonException>(() => OciImageConfig.Parse(nested, OciPlatform.LinuxArm64, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OciImageConfig.Parse(
            "{}"u8.ToArray(), OciPlatform.LinuxArm64, 129));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => OciImageConfig.Parse(
            new byte[OciImageConfig.MaximumBytes + 1], OciPlatform.LinuxArm64, 0));
    }
}
