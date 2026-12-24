using System.Reflection;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// <b>A plugin built for a released version keeps loading in the next one.</b>
    /// A plugin calls the SDK by exact signature. 17ea7eff gave LevelDescriptor a fourteenth
    /// parameter; the AssetFeed plugin, built against 2.18.0, called the thirteen-parameter
    /// constructor, and every one of its charts failed with "Chart load failed. Check provider
    /// settings." (Cody, 2026-12-24). Fixtures/SdkSurface holds the public and protected members of
    /// each released SDK; each must still exist, with the same signature. A member this reports is
    /// put back (AccessibleTrader.Sdk/Compatibility/ReleasedSignatures.cs), not taken off the list.
    ///
    /// <para>At a release, write the new version's list with
    /// <c>ATT_WRITE_SDK_SURFACE=AccessibleTrader.Tests/Fixtures/SdkSurface/&lt;version&gt;.txt</c>
    /// and the filter <c>SdkReleasedSurfaceTests</c>, and commit it.</para>
    /// </summary>
    public class SdkReleasedSurfaceTests
    {
        private static string SurfaceFolder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "SdkSurface");

        public static IEnumerable<object[]> Releases() =>
            Directory.GetFiles(SurfaceFolder, "*.txt").Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

        [Theory]
        [MemberData(nameof(Releases))]
        public void Every_member_of_a_released_SDK_still_exists(string version)
        {
            var released = File.ReadAllLines(Path.Combine(SurfaceFolder, version + ".txt"))
                .Where(l => l.Length > 0).ToList();
            var current = Surface(typeof(LevelDescriptor).Assembly);
            var missing = released.Where(l => !current.Contains(l)).ToList();
            Assert.True(missing.Count == 0,
                $"{missing.Count} member(s) of the {version} SDK are gone; plugins built against it fail with "
                + "MissingMethodException. Put them back in AccessibleTrader.Sdk/Compatibility/ReleasedSignatures.cs:\n"
                + string.Join("\n", missing.Take(20)));
        }

        [Fact]
        public void The_lists_are_real_SDK_surfaces()
        {
            // A list in another format, or an empty one, would pass the check above without checking.
            Assert.Contains("2.18.0", Releases().Select(r => (string)r[0]));
            var list = File.ReadAllLines(Path.Combine(SurfaceFolder, "2.18.0.txt"));
            Assert.True(list.Length > 6000, $"2.18.0 lists {list.Length} members");
            Assert.Contains("AccessibleTrader.Sdk.Models.LevelDescriptor ::  .ctor(System.String, System.Double, System.String, "
                + "AccessibleTrader.Sdk.Models.DashStyle, System.Boolean, System.Single, System.Single, System.String, "
                + "System.String, System.String, System.Boolean, System.Single, System.String)", list);
            var current = Surface(typeof(LevelDescriptor).Assembly);
            Assert.Contains("type AccessibleTrader.Sdk.Models.LevelDescriptor", current);
        }

        [Fact]
        public void The_current_surface_is_written_when_asked()
        {
            string? path = Environment.GetEnvironmentVariable("ATT_WRITE_SDK_SURFACE");
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllLines(path, Surface(typeof(LevelDescriptor).Assembly).OrderBy(x => x, StringComparer.Ordinal));
        }

        /// <summary>One line per visible type and per member a plugin can call or override.</summary>
        internal static HashSet<string> Surface(Assembly asm)
        {
            var set = new HashSet<string>();
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var t in asm.GetTypes().Where(t => t.IsVisible))
            {
                set.Add("type " + t.FullName);
                foreach (var m in t.GetMembers(F))
                {
                    bool visible = m switch
                    {
                        MethodBase mb => mb.IsPublic || mb.IsFamily || mb.IsFamilyOrAssembly,
                        FieldInfo f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly,
                        Type nested => nested.IsVisible,
                        PropertyInfo or EventInfo => true,
                        _ => false
                    };
                    if (!visible) continue;
                    string sig = m switch
                    {
                        MethodBase mb => $"{(mb is MethodInfo mi ? mi.ReturnType.ToString() : "")} {mb.Name}("
                            + string.Join(", ", mb.GetParameters().Select(p => p.ParameterType.ToString())) + ")",
                        FieldInfo f => $"field {f.FieldType} {f.Name}",
                        _ => m.ToString()!
                    };
                    set.Add(t.FullName + " :: " + sig);
                }
            }
            return set;
        }
    }
}
