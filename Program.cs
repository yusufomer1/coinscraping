using System;
using System.Collections.Generic;
using System.Globalization; 
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions; 
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;
using OpenQA.Selenium; 
using OpenQA.Selenium.Chrome; 
using OpenQA.Selenium.Support.UI; 
using SeleniumExtras.WaitHelpers; 

class CoinInfo
{
    public string Name { get; set; } = "N/A";
    public string Symbol { get; set; } = "";
    public decimal? PriceGecko { get; set; }
    public decimal? PricePaprika { get; set; } 
}

class Program
{
    private const int UpdateIntervalHours = 4;
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(UpdateIntervalHours);
    private const int MaxCoinsToProcess = 100; 
    private const string CoinGeckoUrl = "https://www.coingecko.com/tr";
    private const string CoinPaprikaUrl = "https://coinpaprika.com/";
    private const int SeleniumTimeoutSeconds = 3000; 
    private const int SeleniumPostLoadWaitSeconds = 30; 

 
    private static readonly HttpClient httpClient = new HttpClient(); 
    private static List<CoinInfo> latestGeckoData = new List<CoinInfo>(); 
    private static List<CoinInfo> latestPaprikaData = new List<CoinInfo>();
    private static readonly object dataLock = new object();
    static async Task Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");

        Console.WriteLine("--- Multi-Scraper & Comparator Started ---");
        Console.WriteLine($"Data fetched every {UpdateIntervalHours} hours. Comparing common coins.");
        Console.WriteLine($"Processing top {MaxCoinsToProcess} coins from each source.");
        Console.WriteLine("Press CTRL+C to stop.");
        Console.WriteLine("-------------------------------------------------");

        try
        {
            await RunScrapingLoopAsync(); 
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Main] An unhandled exception occurred: {ex.Message}");
        }
        finally
        {
            Console.WriteLine("[Main] Application shutting down.");
            httpClient.Dispose();
        }
    }

    static async Task RunScrapingLoopAsync()
    {
        while (true)
        {
            Console.WriteLine($"\n--- Starting Scrape Cycle ({DateTime.Now:dd.MM.yyyy HH:mm:ss}) ---");

           
            Task<List<CoinInfo>> geckoTask = ScrapeCoinGeckoAsync(); 
            
            Task<List<CoinInfo>> paprikaTask = Task.Run(() => ScrapeCoinPaprika());

         
            await Task.WhenAll(geckoTask, paprikaTask);

          
            var currentGeckoData = await geckoTask;
            var currentPaprikaData = await paprikaTask;

            List<CoinInfo> geckoForCompare;
            List<CoinInfo> paprikaForCompare;

            
            lock (dataLock)
            {
                if (currentGeckoData != null) 
                {
                    latestGeckoData = currentGeckoData;
                }
                {
                    latestGeckoData = currentGeckoData;
                }
                 if (currentPaprikaData != null) 
                 {
                     latestPaprikaData = currentPaprikaData;
                 }
                 else 
                 {
                     latestPaprikaData = currentPaprikaData;
                 }
               
                geckoForCompare = new List<CoinInfo>(latestGeckoData);
                paprikaForCompare = new List<CoinInfo>(latestPaprikaData);
            }

         
            CompareAndPrintResults(geckoForCompare, paprikaForCompare);

            var nextUpdateTime = DateTime.Now.Add(UpdateInterval);
            Console.WriteLine($"\n--- Cycle Complete. Waiting {UpdateIntervalHours} hours... (Next update: {nextUpdateTime:dd.MM.yyyy HH:mm:ss}) ---");
            await Task.Delay(UpdateInterval);
        }
    }
   
   
    static decimal? ParsePrice(string priceStr)
    {
        if (string.IsNullOrWhiteSpace(priceStr) || priceStr == "-" || priceStr == "N/A") return null; 

        var cleaned = Regex.Replace(priceStr, @"[$\s₺]", ""); 
        cleaned = cleaned.Replace(",", "."); 

  
        int lastDot = cleaned.LastIndexOf('.');
        if (lastDot > -1)
        {
            cleaned = cleaned.Substring(0, lastDot).Replace(".", "") + cleaned.Substring(lastDot);
        }

        if (decimal.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal price))
        {
            return price;
        }

        Console.WriteLine($"[ParsePrice] Warning: Could not parse: '{priceStr}' -> Cleaned: '{cleaned}'");
        return null;
    }

      
    static void CompareAndPrintResults(List<CoinInfo> geckoData, List<CoinInfo> paprikaData)
    {
        if (geckoData == null || !geckoData.Any() || paprikaData == null || !paprikaData.Any())
        {
            Console.WriteLine("[Compare] Cannot compare: Data missing from one or both sources.");
            return;
        }

        Console.WriteLine($"\n--- Price Comparison ({DateTime.Now:dd.MM.yyyy HH:mm:ss}) ---");
        Console.WriteLine("Comparing common coins found on both CoinGecko and CoinPaprika...");
        Console.WriteLine("-----------------------------------------------------------------------------------");
        Console.WriteLine($"{"Coin Name",-25} {"Symbol",-8} {"Gecko Price",-18} {"Paprika Price",-18} {"Diff (G-P)",-15} {"% Diff"}");
        Console.WriteLine("-----------------------------------------------------------------------------------");

     
        var paprikaDict = paprikaData
            .Where(p => p?.PricePaprika != null) 
            .GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase) //Aynı isme sahip geckodan gelen öğeleri tek grupta toplamak.
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        int comparedCount = 0;
        var usdCulture = CultureInfo.GetCultureInfo("en-US"); 

        foreach (var geckoCoin in geckoData.Where(g => g?.PriceGecko != null))
        {
            if (paprikaDict.TryGetValue(geckoCoin.Name.Trim(), out CoinInfo? paprikaCoin))
            {
                comparedCount++;
                decimal geckoPrice = geckoCoin.PriceGecko.Value;
                decimal paprikaPrice = paprikaCoin.PricePaprika.Value; 
                decimal difference = geckoPrice - paprikaPrice;
                decimal percentDifference = (paprikaPrice != 0) ? (difference / paprikaPrice * 100) : (geckoPrice != 0 ? 100m : 0m);

                Console.WriteLine($"{geckoCoin.Name,-25} {geckoCoin.Symbol,-8} {geckoPrice.ToString("C", usdCulture),-18} {paprikaPrice.ToString("C", usdCulture),-18} {difference.ToString("C", usdCulture),-15} {percentDifference:N2}%");

                paprikaDict.Remove(geckoCoin.Name.Trim());
            }
        }

        Console.WriteLine("-----------------------------------------------------------------------------------");
        if (comparedCount == 0)
        {
            Console.WriteLine("No common coins with valid prices found to compare in this cycle.");
        }
        else
        {
            Console.WriteLine($"Compared {comparedCount} common coins.");
        }
         Console.WriteLine("-----------------------------------------------------------------------------------");
    }

    
    static async Task<List<CoinInfo>> ScrapeCoinGeckoAsync()
    {
        
        var results = new List<CoinInfo>();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)); 
            var html = await httpClient.GetStringAsync(CoinGeckoUrl, cts.Token);
            var htmlDoc = new HtmlDocument();
            htmlDoc.LoadHtml(html);

            var coinRows = htmlDoc.DocumentNode.SelectNodes("//tbody/tr");

            if (coinRows == null || !coinRows.Any())
            {
                Console.WriteLine("[Gecko] Error: Coin table rows not found.");
                return null;
            }

            foreach (var row in coinRows.Take(MaxCoinsToProcess)) 
            {
                var cells = row.SelectNodes(".//td");
                if (cells == null || cells.Count < 5) continue;

                try
                {
                    string name = cells[2]?.SelectSingleNode(".//div[contains(@class, 'tw-font-semibold')]")?.InnerText.Trim() ?? "N/A";
                    name = name.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "N/A";
                    string symbol = cells[2]?.SelectSingleNode(".//div[contains(@class, 'tw-text-gray-500')]")?.InnerText.Trim().ToUpper() ?? "";
                    string priceStr = cells[4]?.SelectSingleNode(".//span[@data-price-target='price']")?.InnerText.Trim() ?? "N/A";

                    if (name == "N/A") continue;

                    results.Add(new CoinInfo
                    {
                        Name = System.Net.WebUtility.HtmlDecode(name),
                        Symbol = System.Net.WebUtility.HtmlDecode(symbol),
                        PriceGecko = ParsePrice(priceStr)
                    });
                }
                catch (Exception ex) { Console.WriteLine($"[Gecko] Row processing error: {ex.Message}"); }
            }
             Console.WriteLine($"[Gecko] Success: Processed {results.Count} coins.");
             return results;
        }
        catch (OperationCanceledException) { Console.WriteLine($"[Gecko] Error: Timeout fetching data."); return null; }
        catch (HttpRequestException httpEx) { Console.WriteLine($"[Gecko] Error: Network issue - {httpEx.Message}"); return null; }
        catch (Exception ex) { Console.WriteLine($"[Gecko] Error: General failure - {ex.Message}"); return null; }
    }

    
    static List<CoinInfo> ScrapeCoinPaprika()
    {
        
        IWebDriver? driver = null;
        var results = new List<CoinInfo>();

        try
        {
            var options = new ChromeOptions();
            options.AddArgument("--start-maximized");
            options.AddArgument("--disable-gpu");
            options.AddArgument("--log-level=3");
            options.AddArgument("--no-sandbox");
            options.AddArgument("--disable-dev-shm-usage");
            options.AddArgument("--user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
            options.AddExcludedArgument("enable-logging");
            

            var driverService = ChromeDriverService.CreateDefaultService();
            driverService.HideCommandPromptWindow = true;
            driverService.SuppressInitialDiagnosticInformation = true;

            driver = new ChromeDriver(driverService, options);
            driver.Manage().Timeouts().PageLoad = TimeSpan.FromSeconds(SeleniumTimeoutSeconds);
            var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(SeleniumTimeoutSeconds));


            driver.Navigate().GoToUrl(CoinPaprikaUrl);

            
            wait.Until(ExpectedConditions.ElementIsVisible(By.CssSelector("div.cp-table__row")));
            Thread.Sleep(TimeSpan.FromSeconds(2));
           

            HashSet<string> processedCoinNames = new HashSet<string>();
            int noNewDataCount = 0;
            int previousHeight = 0;
            int scrollPixels = 300; 
            int maxNoNewDataAttempts = 5;

            while (true)
            {
               
                IJavaScriptExecutor js = (IJavaScriptExecutor)driver;
                int currentHeight = Convert.ToInt32(js.ExecuteScript("return window.pageYOffset;"));

                var coinRows = driver.FindElements(By.CssSelector("div.cp-table__row"));
                int initialCount = processedCoinNames.Count;

                foreach (var row in coinRows)
                {
                    try
                    {
                        
                        bool isInViewport = (bool)js.ExecuteScript(
                            "var elem = arguments[0];" +
                            "var rect = elem.getBoundingClientRect();" +
                            "return (rect.top >= 0 && rect.bottom <= window.innerHeight);",
                            row);

                        if (!isInViewport || !row.Displayed)
                            continue;

                        string name = row.FindElement(By.XPath(".//div[contains(@class, 'cp-table__cell--title__name')]")).Text.Trim();
                        
                        if (string.IsNullOrWhiteSpace(name) || processedCoinNames.Contains(name))
                            continue;

                        string priceStr = row.FindElement(By.XPath(".//div[contains(@class, 'cp-table__column--price_price__home-overview')]/div[1]")).Text.Trim();
                        
                   
                        string symbol = "";
                        try
                        {
                            symbol = row.FindElement(By.XPath(".//div[contains(@class, 'cp-table__cell--title__symbol')]")).Text.Trim();
                        }
                        catch { /* Symbol is optional */ }

                        results.Add(new CoinInfo
                        {
                            Name = name,
                            Symbol = symbol,
                            PricePaprika = ParsePrice(priceStr)
                        });

                        processedCoinNames.Add(name);
                    }
                    catch (StaleElementReferenceException)
                    {
                        continue;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[Paprika] Row processing error: {ex.Message}");
                    }
                }

               
                if (processedCoinNames.Count == initialCount)
                {
                    noNewDataCount++;
                    if (noNewDataCount >= maxNoNewDataAttempts)
                    {
                        Console.WriteLine("[Paprika] No new data found after multiple attempts. Finishing...");
                        break;
                    }
                }
                else
                {
                    noNewDataCount = 0;
                    Console.WriteLine($"[Paprika] Progress: {processedCoinNames.Count} coins processed...");
                }

                
                js.ExecuteScript($"window.scrollBy(0, {scrollPixels});");
                Thread.Sleep(TimeSpan.FromMilliseconds(500)); 
                Thread.Sleep(TimeSpan.FromSeconds(1)); 

              
                int documentHeight = Convert.ToInt32(js.ExecuteScript("return document.documentElement.scrollHeight;"));
                int windowHeight = Convert.ToInt32(js.ExecuteScript("return window.innerHeight;"));
                int currentScroll = Convert.ToInt32(js.ExecuteScript("return window.pageYOffset;"));

                if (currentScroll + windowHeight >= documentHeight)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                  
                    if (currentHeight == previousHeight)
                    {
                        noNewDataCount++;
                        if (noNewDataCount >= maxNoNewDataAttempts)
                        {
                            Console.WriteLine("[Paprika] Reached bottom of page. Finishing...");
                            break;
                        }
                    }
                }

                previousHeight = currentHeight;
            }

            Console.WriteLine($"[Paprika] Success: Processed total of {results.Count} coins.");
            return results;
        }
        catch (WebDriverTimeoutException)
        {
            Console.WriteLine($"[Paprika] Error: Timeout waiting for page elements.");
            return null;
        }
        catch (WebDriverException wdEx)
        {
            Console.WriteLine($"[Paprika] Error: WebDriver issue - {wdEx.Message}");
            return null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Paprika] Error: General failure - {ex.Message}");
            return null;
        }
        finally
        {
            if (driver != null)
            {
                try { driver.Quit(); }
                catch (Exception qEx) { Console.WriteLine($"[Paprika] Warning: Error quitting driver: {qEx.Message}"); }
            }
        }
    }
}
