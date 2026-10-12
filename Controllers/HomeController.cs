using System.Diagnostics;
using MetalCoreHMIOverview.Models;
using Microsoft.AspNetCore.Mvc;

namespace MetalCoreHMIOverview.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index() => View();

        public IActionResult Viscosity() => View();

        public IActionResult Machine(int id = 1)
        {
            if (id < 1 || id > MachineConfig.Count) return NotFound();
            ViewData["MachineNo"] = id;
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() =>
            View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
