using System;

namespace VIRA.Mobile.Utils;

public static class TimeGreeting
{
    public static string GetGreeting()
    {
        var hour = DateTime.Now.Hour;
        
        if (hour >= 5 && hour < 11)
            return "Selamat Pagi";
        else if (hour >= 11 && hour < 15)
            return "Selamat Siang";
        else if (hour >= 15 && hour < 18)
            return "Selamat Sore";
        else
            return "Selamat Malam";
    }

    public static string GetGreetingEnglish()
    {
        var hour = DateTime.Now.Hour;
        
        if (hour >= 5 && hour < 12)
            return "Good Morning";
        else if (hour >= 12 && hour < 17)
            return "Good Afternoon";
        else if (hour >= 17 && hour < 21)
            return "Good Evening";
        else
            return "Good Night";
    }
    
    public static string GetGreetingEmoji()
    {
        var hour = DateTime.Now.Hour;
        
        if (hour >= 5 && hour < 11)
            return "🌅";
        else if (hour >= 11 && hour < 15)
            return "☀️";
        else if (hour >= 15 && hour < 18)
            return "🌆";
        else
            return "🌙";
    }
}
