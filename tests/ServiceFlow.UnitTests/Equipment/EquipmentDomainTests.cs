using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.UnitTests.Equipment;

public sealed class EquipmentDomainTests
{
    [Fact]
    public void Category_create_trims_values_and_is_active()
    {
        var category = EquipmentCategory.Create(null, "  CAT-1 ", "  Category  ");

        Assert.Equal("CAT-1", category.Code);
        Assert.Equal("Category", category.Name);
        Assert.True(category.IsActive);
        Assert.Null(category.ParentId);
    }

    [Fact]
    public void Category_create_rejects_empty_code()
    {
        Assert.Throws<ArgumentException>(() => EquipmentCategory.Create(null, "   ", "Category"));
    }

    [Fact]
    public void Category_deactivate_and_reactivate_toggle_state()
    {
        var category = EquipmentCategory.Create(null, "CAT-1", "Category");

        category.Deactivate();
        Assert.False(category.IsActive);

        category.Reactivate();
        Assert.True(category.IsActive);
    }

    [Fact]
    public void Model_create_trims_values_and_is_active()
    {
        var categoryId = Guid.NewGuid();

        var model = EquipmentModel.Create(categoryId, "  Manufacturer ", "  Model ", "{}");

        Assert.Equal(categoryId, model.CategoryId);
        Assert.Equal("Manufacturer", model.Manufacturer);
        Assert.Equal("Model", model.ModelName);
        Assert.Equal("{}", model.Specifications);
        Assert.True(model.IsActive);
    }

    [Fact]
    public void Model_create_rejects_empty_category()
    {
        Assert.Throws<ArgumentException>(() =>
            EquipmentModel.Create(Guid.Empty, "Manufacturer", "Model", null));
    }

    [Fact]
    public void Model_change_category_rejects_empty_category()
    {
        var model = EquipmentModel.Create(Guid.NewGuid(), "Manufacturer", "Model", null);

        Assert.Throws<ArgumentException>(() => model.ChangeCategory(Guid.Empty));
    }

    [Fact]
    public void Model_deactivate_and_reactivate_toggle_state()
    {
        var model = EquipmentModel.Create(Guid.NewGuid(), "Manufacturer", "Model", null);

        model.Deactivate();
        Assert.False(model.IsActive);

        model.Reactivate();
        Assert.True(model.IsActive);
    }
}
