using System.ComponentModel.DataAnnotations;

namespace EasyExpenseTracker.Web.Models
{
    public enum ExpenseCategory
    {
        [Display(Name = "Bez kategorii")]
        Uncategorized = 0,

        [Display(Name = "Żywność")]
        Food = 1,

        [Display(Name = "Transport")]
        Transport = 2,

        [Display(Name = "Mieszkanie")]
        Housing = 3,

        [Display(Name = "Zdrowie")]
        Health = 4,

        [Display(Name = "Inne")]
        Other = 5
    }
}
