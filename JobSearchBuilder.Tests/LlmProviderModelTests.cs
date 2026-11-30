using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Services;
using JobSearchBuilder.Services.Providers;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class LlmProviderModelTests
    {
        [TestCase("Anthropic", "anthropic-fast")]
        [TestCase("OpenAI", "openai-fast")]
        [TestCase("Gemini", "gemini-fast")]
        public void ModelId_ConfiguredDefaultTier_ReturnsModelForDefaultTier(string providerName, string expectedModelId)
        {
            AppSettings settings = CreateSettings();

            ILlmProvider provider = LlmProviderFactory.Create(settings, providerName);

            Assert.That(provider.ModelId, Is.EqualTo(expectedModelId));
        }

        private static AppSettings CreateSettings()
        {
            return new AppSettings
            {
                Ai = new AiSettings
                {
                    Provider = "Anthropic",
                    DefaultTier = "Fast",
                    Models = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        {
                            "Anthropic", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                            {
                                { "Balanced", "anthropic-balanced" },
                                { "Fast", "anthropic-fast" }
                            }
                        },
                        {
                            "OpenAI", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                            {
                                { "Balanced", "openai-balanced" },
                                { "Fast", "openai-fast" }
                            }
                        },
                        {
                            "Gemini", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                            {
                                { "Balanced", "gemini-balanced" },
                                { "Fast", "gemini-fast" }
                            }
                        }
                    }
                }
            };
        }
    }
}
