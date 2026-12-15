namespace AlMuhasib.Sync;

/// <summary>معرّفات مزامنة ثابتة لأنواع التسعير والإعدادات الافتراضية.</summary>
public static class ProductPricingSyncIds
{
    public static readonly Guid DefaultPricingType = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0001");
    public static readonly Guid BusinessSettings = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0002");
    public static readonly Guid SharedFeatureSettings = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0003");
}
