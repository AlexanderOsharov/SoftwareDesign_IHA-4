using System.Text;
using System.Text.Json;

namespace CliClient.Services;

public class ApiService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiBaseUrl;

    public ApiService(string apiBaseUrl)
    {
        _apiBaseUrl = apiBaseUrl;
        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(apiBaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public async Task<ApiResponse<T>> PostAsync<T>(string endpoint, object data)
    {
        try
        {
            var json = JsonSerializer.Serialize(data);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            
            var response = await _httpClient.PostAsync(endpoint, content);
            var responseText = await response.Content.ReadAsStringAsync();
            
            if (!response.IsSuccessStatusCode)
            {
                return ApiResponse<T>.CreateError($"HTTP {response.StatusCode}: {responseText}");
            }
            
            try
            {
                var result = JsonSerializer.Deserialize<T>(responseText);
                return ApiResponse<T>.CreateSuccess(result!);
            }
            catch (JsonException ex)
            {
                return ApiResponse<T>.CreateError($"JSON parse error: {ex.Message}\nResponse: {responseText}");
            }
        }
        catch (Exception ex)
        {
            return ApiResponse<T>.CreateError($"Request failed: {ex.Message}");
        }
    }

    public async Task<ApiResponse<T>> GetAsync<T>(string endpoint)
    {
        try
        {
            var response = await _httpClient.GetAsync(endpoint);
            var responseText = await response.Content.ReadAsStringAsync();
            
            if (!response.IsSuccessStatusCode)
            {
                return ApiResponse<T>.CreateError($"HTTP {response.StatusCode}: {responseText}");
            }
            
            try
            {
                var result = JsonSerializer.Deserialize<T>(responseText);
                return ApiResponse<T>.CreateSuccess(result!);
            }
            catch (JsonException ex)
            {
                return ApiResponse<T>.CreateError($"JSON parse error: {ex.Message}\nResponse: {responseText}");
            }
        }
        catch (Exception ex)
        {
            return ApiResponse<T>.CreateError($"Request failed: {ex.Message}");
        }
    }
}

public record ApiResponse<T>(bool Success, T? Data, string? Error)
{
    public static ApiResponse<T> CreateSuccess(T data) => new(true, data, null);
    public static ApiResponse<T> CreateError(string error) => new(false, default, error);
}