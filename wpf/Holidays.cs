using System;

namespace CampusMidnight
{
    // a greeting for the Now page when there is no school on or around a major holiday
    static class Holidays
    {
        // the n-th given weekday of a month
        static DateTime Nth(int year, int month, DayOfWeek day, int n)
        {
            DateTime d = new DateTime(year, month, 1);
            while (d.DayOfWeek != day) d = d.AddDays(1);
            return d.AddDays(7 * (n - 1));
        }

        public static bool Greet(DateTime date, out string title, out string line)
        {
            DateTime d = date.Date;
            int y = d.Year, m = d.Month, n = d.Day;
            title = ""; line = "";
            DateTime thanks = Nth(y, 11, DayOfWeek.Thursday, 4);
            DateTime memorial = new DateTime(y, 5, 31);
            while (memorial.DayOfWeek != DayOfWeek.Monday) memorial = memorial.AddDays(-1);

            if (m == 12 && n == 24) { title = "Happy Christmas Eve"; line = "Enjoy the night before."; }
            else if (m == 12 && n == 25) { title = "Merry Christmas!"; line = "Have a wonderful day."; }
            else if (m == 12 && n == 31) { title = "Happy New Year's Eve"; line = "See you next year."; }
            else if (m == 1 && n == 1) { title = "Happy New Year!"; line = "Here's to a good one."; }
            else if (d == Nth(y, 1, DayOfWeek.Monday, 3)) { title = "Martin Luther King Jr. Day"; line = "No classes to count down today."; }
            else if (d == Nth(y, 2, DayOfWeek.Monday, 3)) { title = "Happy Presidents' Day"; line = "Enjoy the day off."; }
            else if (d == memorial) { title = "Memorial Day"; line = "Remembering those who served."; }
            else if (m == 6 && n == 19) { title = "Happy Juneteenth"; line = "Enjoy the day."; }
            else if (m == 7 && n == 4) { title = "Happy Fourth of July!"; line = "Enjoy the fireworks."; }
            else if (d == Nth(y, 9, DayOfWeek.Monday, 1)) { title = "Happy Labor Day"; line = "A day off well earned."; }
            else if (m == 10 && n == 31) { title = "Happy Halloween!"; line = "Have a spooky one."; }
            else if (m == 11 && n == 11) { title = "Veterans Day"; line = "Thank you to all who served."; }
            else if (d == thanks) { title = "Happy Thanksgiving!"; line = "Enjoy the food and the company."; }
            else if (d == thanks.AddDays(1)) { title = "Happy Thanksgiving weekend"; line = "Enjoy the break."; }
            else return false;
            return true;
        }
    }
}
