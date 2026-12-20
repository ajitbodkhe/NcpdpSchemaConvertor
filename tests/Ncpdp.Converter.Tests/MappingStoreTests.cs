using System.Text.Json;
using System.Text.RegularExpressions;
using Ncpdp.Converter.Mapping;

namespace Ncpdp.Converter.Tests;

/// <summary>Story 4: list, read and save mapping files (REQ-18 to REQ-21, AD-11). Each test runs on a copy.</summary>
public sealed class MappingStoreTests : IDisposable
{
    private const string Forward = "2017071-to-2023011";
    private const string PatientId = Forward + "/segments/patient";
    private const string PharmacyId = Forward + "/segments/pharmacy";
    private const string NewRxId = Forward + "/transactions/newrx";

    private readonly string _root = TestPaths.CopyRoot();
    private readonly InMemoryMappingCache _cache = new();
    private readonly MessageConverter _converter;
    private readonly MappingStore _store;

    public MappingStoreTests()
    {
        _converter = new MessageConverter(_root, _cache);
        _store = new MappingStore(_converter.Loader);
    }

    public void Dispose() => Directory.Delete(_root, true);

    private static string Sample2017 => File.ReadAllText(TestPaths.Sample("2017071", "newrx-sample.xml"));

    private string PathOf(string id) => Path.Combine(_root, "mappings", id + ".json");

    private Dictionary<string, byte[]> Snapshot() =>
        Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(_root, f), File.ReadAllBytes);

    private void AssertUnchanged(Dictionary<string, byte[]> before, params string[] except)
    {
        var after = Snapshot();
        var skip = except.Select(id => Path.GetRelativePath(_root, PathOf(id))).ToHashSet();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach (var (file, bytes) in before)
        {
            if (!skip.Contains(file))
            {
                Assert.True(bytes.AsSpan().SequenceEqual(after[file]), $"{file} changed.");
            }
        }
    }

    [Fact]
    public void List_has_four_files_per_direction()
    {
        var list = _store.List();

        Assert.Equal(8, list.Count);
        foreach (var direction in new[] { Forward, "2023011-to-2017071" })
        {
            var names = list.Where(f => f.Direction == direction).Select(f => $"{f.Kind}:{f.Name}").Order();
            Assert.Equal(["segment:patient", "segment:pharmacy", "segment:prescriber", "transaction:newrx"], names);
        }

        Assert.Contains(list, f => f.Id == PatientId && f.Kind == MappingStore.SegmentKind);
        Assert.Contains(list, f => f.Id == NewRxId && f.Kind == MappingStore.TransactionKind);
    }

    [Fact]
    public void Read_returns_the_file_json()
    {
        var read = _store.Read(PatientId);

        Assert.Equal(MappingStoreStatus.Ok, read.Status);
        Assert.Empty(read.Reasons);
        Assert.Equal(File.ReadAllText(PathOf(PatientId)), read.Raw);
        var rule = JsonDocument.Parse(read.Raw!).RootElement.GetProperty("rules")[0];
        Assert.Equal("rename", rule.GetProperty("op").GetString());
        Assert.Equal("HumanPatient/Gender", rule.GetProperty("path").GetString());
        Assert.Equal("SexAtBirth", rule.GetProperty("to").GetString());
    }

    [Fact]
    public void Read_of_a_broken_file_returns_reasons_and_raw_text()
    {
        const string broken = "{ \"segment\":";
        File.WriteAllText(PathOf(PharmacyId), broken);

        var read = _store.Read(PharmacyId);

        Assert.Equal(MappingStoreStatus.Invalid, read.Status);
        Assert.Equal(broken, read.Raw);
        var reason = Assert.Single(read.Reasons);
        Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
        Assert.Equal($"mappings/{PharmacyId}.json", reason.File);
        Assert.Contains(reason.File!, reason.Message);
    }

    [Fact]
    public void A_broken_sibling_file_does_not_refuse_reading_or_saving_another_file()
    {
        File.WriteAllText(PathOf(PharmacyId), "{ \"segment\":");

        var read = _store.Read(PatientId);
        Assert.Equal(MappingStoreStatus.Ok, read.Status);
        Assert.Empty(read.Reasons);

        var saved = _store.Save(PatientId,
            "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"rename\", \"path\": \"HumanPatient/Gender\", \"to\": \"Sex\" } ] }");
        Assert.Equal(MappingStoreStatus.Ok, saved.Status);
        Assert.Contains("\"Sex\"", File.ReadAllText(PathOf(PatientId)));

        // The broken file itself still reads as 422.
        Assert.Equal(MappingStoreStatus.Invalid, _store.Read(PharmacyId).Status);
    }

    [Theory]
    [InlineData("../envelope")]
    [InlineData(Forward + "/../envelope")]
    [InlineData("nope")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_id_is_not_found_and_writes_nothing(string? id)
    {
        var before = Snapshot();

        Assert.Equal(MappingStoreStatus.NotFound, _store.Read(id).Status);
        Assert.Equal(MappingStoreStatus.NotFound, _store.Save(id, "{ \"segment\": \"X\", \"rules\": [] }").Status);

        AssertUnchanged(before);
    }

    [Fact]
    public void Save_with_op_copy_is_refused_and_the_file_is_unchanged()
    {
        var before = Snapshot();

        var saved = _store.Save(PatientId,
            "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"copy\", \"path\": \"HumanPatient/Gender\", \"to\": \"SexAtBirth\" } ] }");

        Assert.Equal(MappingStoreStatus.Invalid, saved.Status);
        var reason = Assert.Single(saved.Reasons);
        Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
        Assert.Equal($"mappings/{PatientId}.json", reason.File);
        Assert.Equal("rules[0]", reason.Rule);
        Assert.Contains("copy", reason.Message);
        AssertUnchanged(before);
    }

    [Fact]
    public void Save_of_a_rename_without_to_is_refused_and_the_file_is_unchanged()
    {
        var before = Snapshot();

        var saved = _store.Save(PatientId,
            "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"rename\", \"path\": \"HumanPatient/Gender\" } ] }");

        Assert.Equal(MappingStoreStatus.Invalid, saved.Status);
        var reason = Assert.Single(saved.Reasons);
        Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
        Assert.Equal("rules[0]", reason.Rule);
        AssertUnchanged(before);
    }

    [Fact]
    public void Save_of_invalid_json_is_refused_and_the_file_is_unchanged()
    {
        var before = Snapshot();

        var saved = _store.Save(NewRxId, "{ \"transaction\": ");

        Assert.Equal(MappingStoreStatus.Invalid, saved.Status);
        Assert.Equal(ReasonCode.ConfigInvalid, Assert.Single(saved.Reasons).Code);
        AssertUnchanged(before);
    }

    [Fact]
    public void Save_of_an_overlapping_transaction_rule_names_both_rules_and_the_file_is_unchanged()
    {
        var before = Snapshot();
        var json = File.ReadAllText(PathOf(NewRxId)).Replace(
            "\"rules\": [",
            "\"rules\": [\n    { \"op\": \"drop\", \"path\": \"MedicationPrescribed/Note\" },\n" +
            "    { \"op\": \"rename\", \"path\": \"Patient/HumanPatient/Gender\", \"to\": \"Sex\" },");

        var saved = _store.Save(NewRxId, json);

        Assert.Equal(MappingStoreStatus.Invalid, saved.Status);
        var reason = Assert.Single(saved.Reasons);
        Assert.Equal(ReasonCode.ConfigInvalid, reason.Code);
        Assert.Contains($"mappings/{PatientId}.json rules[0]", reason.Message);
        Assert.Contains($"mappings/{NewRxId}.json rules[1]", reason.Message);
        AssertUnchanged(before);
    }

    [Fact]
    public void Save_of_a_segment_with_two_rules_on_one_path_is_refused()
    {
        var before = Snapshot();

        // Overlap is an AD-5 check on the composed set, so a segment save runs it through every
        // transaction of its direction that mounts the segment.
        var saved = _store.Save(PatientId,
            "{ \"segment\": \"Patient\", \"rules\": [ { \"op\": \"rename\", \"path\": \"HumanPatient/Gender\", \"to\": \"SexAtBirth\" }, " +
            "{ \"op\": \"drop\", \"path\": \"HumanPatient/Gender\" } ] }");

        Assert.Equal(MappingStoreStatus.Invalid, saved.Status);
        Assert.Contains("rules[0]", Assert.Single(saved.Reasons).Message);
        AssertUnchanged(before);
    }

    [Fact]
    public void Valid_save_writes_two_space_json_and_the_next_conversion_uses_it()
    {
        var first = _converter.Convert(Sample2017, "2023011");
        Assert.True(first.Outcome == Outcome.Converted, FixtureTests.Describe(first));
        Assert.NotNull(_cache.Get(Forward, "NewRx"));
        var before = Snapshot();

        var saved = _store.Save(PatientId,
            "{\"segment\":\"Patient\",\"rules\":[{\"op\":\"rename\",\"path\":\"HumanPatient/Gender\",\"to\":\"Sex\"}]}");

        Assert.Equal(MappingStoreStatus.Ok, saved.Status);
        Assert.Empty(saved.Reasons);
        var text = File.ReadAllText(PathOf(PatientId));
        Assert.Equal(
            "{\n  \"segment\": \"Patient\",\n  \"rules\": [\n    { \"op\": \"rename\", \"path\": \"HumanPatient/Gender\", \"to\": \"Sex\" }\n  ]\n}\n",
            text);
        Assert.False(File.Exists(PathOf(PatientId) + ".tmp"));
        AssertUnchanged(before, PatientId);
        // AD-9: the save removes the affected set even when the file time did not move.
        Assert.Null(_cache.Get(Forward, "NewRx"));

        var next = _converter.Convert(Sample2017, "2023011");

        Assert.Equal(Outcome.CannotConvert, next.Outcome);
        Assert.Contains(next.Reasons, r => r.Code == ReasonCode.OutputSchemaInvalid && Regex.IsMatch(r.Message, @"\bSex\b"));
    }

    [Fact]
    public void Saving_the_current_content_reproduces_the_shipped_segment_file()
    {
        var original = File.ReadAllText(PathOf(PatientId));

        Assert.Equal(MappingStoreStatus.Ok, _store.Save(PatientId, original).Status);

        Assert.Equal(original, File.ReadAllText(PathOf(PatientId)));
        Assert.Equal(Outcome.Converted, _converter.Convert(Sample2017, "2023011").Outcome);
    }

    [Fact]
    public void Valid_transaction_save_keeps_mounts_and_conversion()
    {
        var original = File.ReadAllText(PathOf(NewRxId));

        Assert.Equal(MappingStoreStatus.Ok, _store.Save(NewRxId, original).Status);

        var text = File.ReadAllText(PathOf(NewRxId));
        Assert.Contains("\n  \"mounts\": [\n    { \"segment\": \"patient\", \"at\": \"Patient\" },", text);
        Assert.All(text.Split('\n').Where(l => l.Length > 0 && l[0] == ' '), l => Assert.Equal(0, (l.Length - l.TrimStart().Length) % 2));
        Assert.Equal(Outcome.Converted, _converter.Convert(Sample2017, "2023011").Outcome);
    }

    [Fact]
    public void Disk_edit_is_used_on_the_next_conversion_without_restart()
    {
        Assert.Equal(Outcome.Converted, _converter.Convert(Sample2017, "2023011").Outcome);

        var path = PathOf(PatientId);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"SexAtBirth\"", "\"Sex\""));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));

        var next = _converter.Convert(Sample2017, "2023011");

        Assert.Equal(Outcome.CannotConvert, next.Outcome);
        Assert.Contains(next.Reasons, r => r.Code == ReasonCode.OutputSchemaInvalid && Regex.IsMatch(r.Message, @"\bSex\b"));
    }
}
