using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace WebApplication1.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class WeatherForecastController : ControllerBase
    {
        private static readonly string[] Summaries =
        [
            "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
        ];

        [HttpGet(Name = "GetWeatherForecast")]
        public IEnumerable<WeatherForecast> Get()
        {
            return Enumerable.Range(1, 5).Select(index => new WeatherForecast
            {
                Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                TemperatureC = Random.Shared.Next(-20, 55),
                Summary = Summaries[Random.Shared.Next(Summaries.Length)]
            })
            .ToArray();
        }

        static CaptchaInfo _captchaInfo = new CaptchaInfo();
        /// <summary>
        /// 中文验证码服务端实例
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpGet("Clicaptcha"), HttpPost("Clicaptcha")]
        [EnableCors("AllowSpecificOrigin")]
        public object GetClicaptcha([FromForm]RequestParam request)
        {
            CliCaptcha captchaInfo = new CliCaptcha();
            if (request.Do == "check")
            {
                var c = captchaInfo.Check(_captchaInfo, request.Info);
                return new {data = c ? 1 : 0};
            }
            var v = captchaInfo.Create();
            _captchaInfo = v;
            var correctTexts = v.CorrectTexts.Select(it => it.Text).Take(4);
            return new
            {
                correctTexts,
                image = v.Image
            };
        }
    }
}
