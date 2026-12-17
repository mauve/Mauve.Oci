namespace Mauve.Oci.Tests;

[TestClass]
public sealed class DependencyDirectionTests
{
    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-007")]
    public void Mauve_Oci_references_only_the_base_class_library()
    {
        var references = typeof(OciDigest).Assembly.GetReferencedAssemblies()
            .Select(static name => name.Name!)
            .Where(static name => name is not ("System" or "netstandard" or "mscorlib") && !name.StartsWith("System.", StringComparison.Ordinal))
            .ToArray();

        Assert.IsEmpty(references);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-007")]
    public void Mauve_Oci_Storage_never_references_Fleet_or_Build_assemblies()
    {
        var references = typeof(Storage.OciAnonymousImagePuller).Assembly.GetReferencedAssemblies()
            .Select(static name => name.Name!)
            .Where(static name => name.StartsWith("Mauve.Fleet", StringComparison.Ordinal) || name.StartsWith("Mauve.Build", StringComparison.Ordinal))
            .ToArray();

        Assert.IsEmpty(references);
    }
}
