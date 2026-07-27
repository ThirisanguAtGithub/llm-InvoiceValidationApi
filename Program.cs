using InvoiceValidationApi.Data;
using InvoiceValidationApi.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Controllers + Swagger
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Invoice Validation API",
        Version = "v1",
        Description = "Validates vendor invoices against Purchase Orders using a local LLM (Ollama) for extraction + semantic matching, and deterministic code for numeric checks."
    });
});

// SQLite
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

// HttpClient for Ollama
builder.Services.AddHttpClient<IOllamaService, OllamaService>();

// Application services
builder.Services.AddScoped<IPdfTextExtractorService, PdfTextExtractorService>();
builder.Services.AddScoped<IComparisonService, ComparisonService>();
builder.Services.AddScoped<IValidationPipelineService, ValidationPipelineService>();

var app = builder.Build();

// Ensure database + tables exist on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Invoice Validation API v1");
    c.RoutePrefix = string.Empty; // Swagger UI at root ("/") for quick demo access
});

app.UseAuthorization();
app.MapControllers();

app.Run();
