using System.Globalization;

namespace CliClient.Services;

public class InputService
{
    public bool TryParseAmount(string? input, out decimal amount)
    {
        amount = 0;
        
        if (string.IsNullOrWhiteSpace(input))
        {
            Console.WriteLine("❌ Сумма не может быть пустой");
            return false;
        }
        
        var clean = input
            .Replace(" ", "")
            .Replace(",", ".")
            .Replace("р", "")
            .Replace("руб", "")
            .Replace("₽", "")
            .Trim();
        
        if (!decimal.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out amount))
        {
            Console.WriteLine("❌ Неверный формат суммы. Используйте числа, например: 150.75");
            return false;
        }
        
        if (amount <= 0)
        {
            Console.WriteLine("❌ Сумма должна быть положительной");
            return false;
        }
        
        if (amount > 1000000000) // 1 миллиард
        {
            Console.WriteLine("⚠️ Сумма слишком большая. Максимум 1 000 000 000");
            return false;
        }
        
        return true;
    }
    
    public bool TryParseGuid(string? input, out Guid guid, string fieldName = "ID")
    {
        guid = Guid.Empty;
        
        if (string.IsNullOrWhiteSpace(input))
        {
            Console.WriteLine($"❌ {fieldName} не может быть пустым");
            return false;
        }
        
        if (!Guid.TryParse(input, out guid))
        {
            Console.WriteLine($"❌ Неверный формат {fieldName}. Используйте формат GUID");
            return false;
        }
        
        return true;
    }
    
    public string ReadLineWithDefault(string prompt, string? defaultValue = null)
    {
        Console.Write(prompt);
        if (!string.IsNullOrEmpty(defaultValue))
        {
            Console.Write($" [{defaultValue}] ");
        }
        
        var input = Console.ReadLine()?.Trim();
        
        if (string.IsNullOrEmpty(input) && !string.IsNullOrEmpty(defaultValue))
        {
            return defaultValue;
        }
        
        return input ?? string.Empty;
    }
    
    public bool Confirm(string question)
    {
        Console.Write($"{question} (да/нет): ");
        var response = Console.ReadLine()?.Trim().ToLower();
        
        return response == "да" || response == "д" || response == "yes" || response == "y";
    }
}