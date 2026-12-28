using System;
using System.ClientModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OpenAI;
using OpenAI.Models;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Services.Integrations.OpenAI;

internal sealed class OpenAIModelCatalogClient : IOpenAIModelCatalogClient
{
    public async Task<OpenAIModelCatalogResult> GetModelIdsAsync
    (
        string endPoint,
        string apiKey,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(endPoint))
        {
            return OpenAIModelCatalogResult.Failure(Lang.Current.ModelCatalog.EndpointRequired);
        }

        if (!Uri.TryCreate(endPoint, UriKind.Absolute, out Uri? endpointUri))
        {
            return OpenAIModelCatalogResult.Failure(Lang.Current.ModelCatalog.EndpointInvalid);
        }

        var options = new OpenAIClientOptions
        {
            Endpoint = endpointUri,
        };
        var client = new OpenAIClient(new ApiKeyCredential(string.IsNullOrEmpty(apiKey) ? "unused" : apiKey), options);
        OpenAIModelClient modelClient = client.GetOpenAIModelClient();
        ClientResult<OpenAIModelCollection> result;
        try
        {
            result = await modelClient.GetModelsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ClientResultException exception)
        {
            return Failure(Lang.Current.ModelCatalog.ResponseError, exception);
        }
        catch (JsonException exception)
        {
            return Failure(Lang.Current.ModelCatalog.JsonInvalid, exception);
        }
        catch (HttpRequestException exception)
        {
            return Failure(Lang.Current.ModelCatalog.ConnectionFailed, exception);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return OpenAIModelCatalogResult.Failure(Lang.Current.ModelCatalog.Timeout);
        }
        catch (IOException exception)
        {
            return Failure(Lang.Current.ModelCatalog.ReadFailed, exception);
        }
        catch (InvalidOperationException exception)
        {
            return Failure(Lang.Current.ModelCatalog.ProtocolInvalid, exception);
        }

        var modelIds = new List<string>(result.Value.Count);
        var uniqueModelIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < result.Value.Count; index++)
        {
            string modelId = result.Value[index].Id;
            if (string.IsNullOrWhiteSpace(modelId))
            {
                return OpenAIModelCatalogResult.Failure(Localizations.Lang.Format(Lang.Current.ModelCatalog.BlankId, index + 1));
            }

            if (!uniqueModelIds.Add(modelId))
            {
                return OpenAIModelCatalogResult.Failure(Localizations.Lang.Format(Lang.Current.ModelCatalog.DuplicateId, modelId));
            }

            modelIds.Add(modelId);
        }

        return OpenAIModelCatalogResult.Success(modelIds);
    }

    private static OpenAIModelCatalogResult Failure(string message, Exception exception)
    {
        ((DesktopApplication.Current as App)?.ProcessLogger).LogDiagnostic("[OpenAIModelCatalogClient]", "获取 OpenAI 模型列表失败。", exception);
        return OpenAIModelCatalogResult.Failure(message);
    }
}