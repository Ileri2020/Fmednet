namespace EEE.Components.Forms;

public sealed record AdminFormDefinition(string Name, string Model, AdminFormField[] Fields);

public sealed record AdminFormField(
    string Name,
    string Label,
    bool Required = false,
    string Kind = "text",
    string[]? Options = null);

public static class AdminFormCatalog
{
    public static IReadOnlyList<AdminFormDefinition> All { get; } = new AdminFormDefinition[]
    {
        new("User", "user",
        [
            new("name", "Name", Required: true),
            new("email", "Email", Required: true),
            new("password", "Password", Required: true),
            new("avatarUrl", "Avatar URL"),
            new("role", "Role", Kind: "picker", Options: ["customer", "professional", "wholesaler", "staff", "admin"]),
            new("verificationStatus", "Verification status", Kind: "picker", Options: ["unverified", "pending", "verified", "rejected"])
        ]),
        new("Product", "product",
        [
            new("name", "Name", Required: true),
            new("storeType", "Store type", Kind: "picker", Options: ["PHARMACY", "SUPERMARKET"]),
            new("description", "Description"),
            new("price", "Price", Kind: "number", Required: true),
            new("costPrice", "Cost price", Kind: "number"),
            new("categoryId", "Category ID"),
            new("brand", "Brand"),
            new("weight", "Weight"),
            new("images", "Image URLs (comma separated)", Kind: "csv"),
            new("healthConcerns", "Health concerns (comma separated)", Kind: "csv"),
            new("activeIngredients", "Active ingredients (comma separated)", Kind: "csv"),
            new("scarce", "Scarce", Kind: "boolean"),
            new("regulatoryClassification", "Regulatory classification", Kind: "picker", Options: ["OTC", "Prescription", "Controlled"]),
            new("requiresPrescription", "Requires prescription", Kind: "boolean"),
            new("bulkPrices", "Bulk prices (JSON array)", Kind: "json")
        ]),
        new("Category", "category",
        [
            new("name", "Name", Required: true),
            new("description", "Description"),
            new("image", "Image URL")
        ]),
        new("Stock", "stock",
        [
            new("productId", "Product ID", Required: true),
            new("addedQuantity", "Quantity", Kind: "number", Required: true),
            new("costPerProduct", "Cost per product", Kind: "number"),
            new("pricePerProduct", "Price per product", Kind: "number")
        ]),
        new("FeaturedProduct", "featuredProduct",
        [
            new("productId", "Product ID", Required: true)
        ]),
        new("Review", "likes",
        [
            new("ministryId", "Ministry ID"),
            new("contentId", "Post ID", Required: true),
            new("userId", "User ID", Required: true)
        ]),
        new("Notification", "notification",
        [
            new("userId", "User ID", Required: true),
            new("message", "Message", Required: true)
        ]),
        new("Payment", "payment",
        [
            new("cartId", "Cart ID", Required: true),
            new("method", "Payment method", Required: true),
            new("amount", "Amount", Kind: "number", Required: true),
            new("tx_ref", "Transaction reference", Required: true)
        ]),
        new("Refund", "refund",
        [
            new("cartId", "Cart ID", Required: true),
            new("amount", "Amount", Kind: "number", Required: true),
            new("reason", "Reason", Required: true),
            new("status", "Status", Kind: "picker", Options: ["pending", "approved", "rejected"])
        ]),
        new("Cart", "cart",
        [
            new("userId", "User ID", Required: true),
            new("productId", "Product ID", Required: true),
            new("quantity", "Quantity", Kind: "number", Required: true),
            new("total", "Total", Kind: "number"),
            new("pharmacistSummary", "Pharmacist summary"),
            new("status", "Status", Kind: "picker", Options: ["pending", "unconfirmed", "paid"])
        ]),
        new("Coupon", "coupon",
        [
            new("code", "Code", Required: true),
            new("discount", "Discount", Kind: "number", Required: true),
            new("type", "Discount type", Kind: "picker", Options: ["fixed", "percentage"]),
            new("expiresAt", "Expiry date (YYYY-MM-DD)", Kind: "date"),
            new("active", "Active", Kind: "boolean")
        ]),
        new("DeliveryFee", "deliveryFee",
        [
            new("country", "Country"),
            new("state", "State", Required: true),
            new("city", "City"),
            new("region", "Region"),
            new("price", "Fee", Kind: "number", Required: true)
        ]),
        new("ShippingAddress", "shippingAddress",
        [
            new("userId", "User ID", Required: true),
            new("address", "Address", Required: true),
            new("city", "City", Required: true),
            new("state", "State", Required: true),
            new("zip", "Postcode"),
            new("country", "Country", Required: true),
            new("phone", "Phone")
        ]),
        new("Post", "post",
        [
            new("title", "Title", Required: true),
            new("description", "Description"),
            new("contentUrl", "Content URL"),
            new("authorId", "Author ID", Required: true)
        ])
    };
}
