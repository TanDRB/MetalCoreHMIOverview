using System.Diagnostics;
using MetalCoreHMIOverview.Models;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Mvc;

namespace MetalCoreHMIOverview.Controllers
{
    public class HomeController : Controller
    {
        private readonly IMachineCatalog _machines;

        public HomeController(IMachineCatalog machines) => _machines = machines;

        public IActionResult Index() => View();

        public IActionResult Viscosity() => View();

        public IActionResult Machine(int id = 1)
        {
            if (!_machines.Contains(id)) return NotFound();
            ViewData["MachineNo"] = id;
            ViewData["MachineName"] = _machines.NameOf(id);
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() =>
            View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
