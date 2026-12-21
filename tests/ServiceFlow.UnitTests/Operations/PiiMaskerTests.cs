using ServiceFlow.Application.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class PiiMaskerTests
{
    [Fact]
    public void Mask_email_keeps_first_character_and_domain()
    {
        Assert.Equal("i***@example.test", PiiMasker.MaskEmail("ivan.petrov@example.test"));
        Assert.Equal(string.Empty, PiiMasker.MaskEmail(""));
        Assert.Equal("***", PiiMasker.MaskEmail("not-an-email"));
    }

    [Fact]
    public void Mask_phone_keeps_last_four_digits()
    {
        Assert.Equal("***4567", PiiMasker.MaskPhone("+7 999 123-45-67"));
        Assert.Equal("***", PiiMasker.MaskPhone("1234"));
        Assert.Equal(string.Empty, PiiMasker.MaskPhone(" "));
    }

    [Fact]
    public void Mask_name_and_address_follow_rules()
    {
        Assert.Equal("I***", PiiMasker.MaskName("Ivan Petrov"));
        Assert.Equal(string.Empty, PiiMasker.MaskName(" "));
        Assert.Equal("***", PiiMasker.MaskAddress("Moscow, Tverskaya 1"));
        Assert.Equal(string.Empty, PiiMasker.MaskAddress(""));
    }

    [Fact]
    public void Mask_text_removes_raw_email_and_phone()
    {
        var masked = PiiMasker.MaskText("Contact ivan@example.test or +7 999 123-45-67");
        Assert.DoesNotContain("ivan@example.test", masked);
        Assert.DoesNotContain("9991234567", masked.Replace(" ", "").Replace("-", ""));
        Assert.Contains("i***@example.test", masked);
        Assert.Contains("***4567", masked);
    }

    [Fact]
    public void Pii_policy_allows_unmasked_values_only_for_administrator_and_dispatcher()
    {
        Assert.True(PiiPolicy.CanViewUnmaskedPii(new[] { "Administrator" }));
        Assert.True(PiiPolicy.CanViewUnmaskedPii(new[] { "Dispatcher" }));
        Assert.False(PiiPolicy.CanViewUnmaskedPii(new[] { "Technician" }));
        Assert.False(PiiPolicy.CanViewUnmaskedPii(new[] { "Manager" }));
        Assert.False(PiiPolicy.CanViewUnmaskedPii(Array.Empty<string>()));
    }
}
