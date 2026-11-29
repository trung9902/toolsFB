using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using MailKit.Net.Imap;
using MailKit.Security;

namespace Tests
{
    public class TestTlsImap
    {
        private static int passed = 0;
        private static int failed = 0;

        private static void Assert(string testName, bool condition, string detail = "")
        {
            if (condition)
            {
                Console.WriteLine($"[PASS] {testName}");
                passed++;
            }
            else
            {
                Console.WriteLine($"[FAIL] {testName} - {detail}");
                failed++;
            }
        }

        public static int Main(string[] args)
        {
            Console.WriteLine("========================================================");
            Console.WriteLine("[TT-S01] TLS IMAP CERTIFICATE VALIDATION REGRESSION SUITE");
            Console.WriteLine("========================================================");

            // 1. Functional Test: Untrusted certificate must trigger SslHandshakeException
            TestUntrustedCertificateHandshakeRejection();

            // 2. Vulnerability Demonstration: Callback override bypasses security
            TestBypassVulnerabilityDemonstration();

            // 3. Static/Source Regression: Core/Commom.cs must not bypass TLS
            TestSourceVerificationCommom();

            // 4. Static/Source Regression: Core/CheckpointClassifier.cs must not bypass TLS
            TestSourceVerificationCheckpointClassifier();

            // 5. Static/Source Regression: Legacy/D831098B.cs must not bypass TLS
            TestSourceVerificationLegacy();

            Console.WriteLine("========================================================");
            Console.WriteLine($"RESULTS: {passed} PASSED, {failed} FAILED");
            Console.WriteLine("========================================================");

            return failed == 0 ? 0 : 1;
        }

        private static void TestUntrustedCertificateHandshakeRejection()
        {
            TcpListener listener = null;
            try
            {
                using (var rsa = RSA.Create(2048))
                {
                    var req = new CertificateRequest("cn=untrusted-mitm.local", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
                    var pfx = new X509Certificate2(cert.Export(X509ContentType.Pfx));

                    listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;

                    Task.Run(() =>
                    {
                        try
                        {
                            var client = listener.AcceptTcpClient();
                            using (var ssl = new SslStream(client.GetStream(), false))
                            {
                                ssl.AuthenticateAsServer(pfx, false, SslProtocols.Tls12, false);
                                var sw = new StreamWriter(ssl) { AutoFlush = true };
                                sw.WriteLine("* OK Mock IMAP Server Ready");
                            }
                        }
                        catch { }
                    });

                    bool threwSslException = false;
                    try
                    {
                        using (var client = new ImapClient())
                        {
                            // Standard client without bypass callback
                            client.Connect("127.0.0.1", port, SecureSocketOptions.SslOnConnect);
                        }
                    }
                    catch (SslHandshakeException)
                    {
                        threwSslException = true;
                    }
                    catch (System.Security.Authentication.AuthenticationException)
                    {
                        threwSslException = true;
                    }
                    catch (Exception ex)
                    {
                        threwSslException = ex.InnerException is System.Security.Authentication.AuthenticationException || ex.GetType().Name.Contains("Ssl");
                    }

                    Assert("Untrusted certificate rejected with SslHandshakeException", threwSslException);
                }
            }
            catch (Exception ex)
            {
                Assert("Untrusted certificate rejected with SslHandshakeException", false, ex.Message);
            }
            finally
            {
                listener?.Stop();
            }
        }

        private static void TestBypassVulnerabilityDemonstration()
        {
            TcpListener listener = null;
            try
            {
                using (var rsa = RSA.Create(2048))
                {
                    var req = new CertificateRequest("cn=untrusted-mitm.local", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
                    var pfx = new X509Certificate2(cert.Export(X509ContentType.Pfx));

                    listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;

                    Task.Run(() =>
                    {
                        try
                        {
                            var client = listener.AcceptTcpClient();
                            using (var ssl = new SslStream(client.GetStream(), false))
                            {
                                ssl.AuthenticateAsServer(pfx, false, SslProtocols.Tls12, false);
                                var sw = new StreamWriter(ssl) { AutoFlush = true };
                                sw.WriteLine("* OK Mock IMAP Server Ready");
                            }
                        }
                        catch { }
                    });

                    bool bypassSucceeded = false;
                    using (var client = new ImapClient())
                    {
                        // Explicitly demonstrate that accept-all bypassed validation
                        client.ServerCertificateValidationCallback = (s, c, h, e) => true;
                        client.Connect("127.0.0.1", port, SecureSocketOptions.SslOnConnect);
                        bypassSucceeded = client.IsConnected;
                        client.Disconnect(true);
                    }

                    Assert("Bypass callback accepts untrusted cert (confirms vulnerability mechanism)", bypassSucceeded);
                }
            }
            catch (Exception ex)
            {
                Assert("Bypass callback accepts untrusted cert", false, ex.Message);
            }
            finally
            {
                listener?.Stop();
            }
        }

        private static void TestSourceVerificationCommom()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\Core\Commom.cs");
            if (!File.Exists(path)) path = @"Core\Commom.cs";
            if (!File.Exists(path))
            {
                Assert("Core/Commom.cs does not contain accept-all callback", false, "File not found: " + path);
                return;
            }

            string content = File.ReadAllText(path);
            bool hasBypass = content.Contains("ServerCertificateValidationCallback") && content.Contains("=> true");
            Assert("Core/Commom.cs does not contain accept-all callback", !hasBypass, "Found ServerCertificateValidationCallback = ... => true in Core/Commom.cs");
        }

        private static void TestSourceVerificationCheckpointClassifier()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\Core\CheckpointClassifier.cs");
            if (!File.Exists(path)) path = @"Core\CheckpointClassifier.cs";
            if (!File.Exists(path))
            {
                Assert("Core/CheckpointClassifier.cs does not contain accept-all callback", false, "File not found: " + path);
                return;
            }

            string content = File.ReadAllText(path);
            bool hasBypass = content.Contains("ServerCertificateValidationCallback") && content.Contains("=> true");
            Assert("Core/CheckpointClassifier.cs does not contain accept-all callback", !hasBypass, "Found ServerCertificateValidationCallback = ... => true in Core/CheckpointClassifier.cs");
        }

        private static void TestSourceVerificationLegacy()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\Legacy\D831098B.cs");
            if (!File.Exists(path)) path = @"Legacy\D831098B.cs";
            if (!File.Exists(path))
            {
                Assert("Legacy/D831098B.cs does not contain accept-all callback", false, "File not found: " + path);
                return;
            }

            string content = File.ReadAllText(path);
            bool hasBypass = content.Contains("ServerCertificateValidationCallback") && content.Contains("=> true");
            Assert("Legacy/D831098B.cs does not contain accept-all callback", !hasBypass, "Found ServerCertificateValidationCallback = ... => true in Legacy/D831098B.cs");
        }
    }
}