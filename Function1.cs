using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace DataverseFunction
{
    public class Function1
    {
        private readonly ILogger<Function1> _logger;
                
        private readonly HttpClient _httpClient;

        public Function1(ILogger<Function1> logger)
        {
            _logger = logger;
        }

        [Function("Function1")]        
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get","post")] HttpRequestData req)
        {
            _logger.LogInformation("C# HTTP trigger function processed a request.");


            string serviceName = "";
            string serviceStatus = "";

            if (req.Method.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                serviceName = req.Query["serviceName"];
                serviceStatus = req.Query["serviceStatus"];               

            }
            else if (req.Method.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                // Read the request body
                string requestBody = await new StreamReader(req.Body).ReadToEndAsync();

                if (string.IsNullOrEmpty(requestBody))
                {
                    var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
                    await badResponse.WriteStringAsync("Request body cannot be empty");
                    return badResponse;
                }

                // Parse the incoming data
                var updateData = JsonSerializer.Deserialize<Dictionary<string, object>>(requestBody);

                serviceName = updateData.ContainsKey("serviceName") ? updateData["serviceName"]?.ToString() : null;
                serviceStatus = updateData.ContainsKey("ServiceStatus") ? updateData["ServiceStatus"]?.ToString() : null;
               
            }


            if (string.IsNullOrEmpty(serviceName) || string.IsNullOrEmpty(serviceStatus))
            {
                var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
                await badResponse.WriteStringAsync("Please provide both 'serviceName' and 'serviceStatus'.");
                return badResponse;
            }

            try
            {
                
                var Dataverse_ConnectionString = Environment.GetEnvironmentVariable("Dataverse_ConnectionString");

                Program app = new();
                ServiceClient serviceClient = new(Dataverse_ConnectionString);

                EnsureOperationalDashboardEntityExists(serviceClient);
               
                DateTime lastUpdatedValue = DateTime.Now;

                if (string.IsNullOrEmpty(serviceName) || string.IsNullOrEmpty(serviceStatus))
                {
                    var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
                    await badResponse.WriteStringAsync("Both 'serviceName' and 'ServiceStatus' must have values.");
                    return badResponse;
                }

                UpsertOperationalDashboardRecord(serviceClient, serviceName, serviceStatus, lastUpdatedValue);

               
                serviceClient.Dispose();

                Console.WriteLine("Press any key to undo environment data changes.");
                               

                var response = req.CreateResponse(HttpStatusCode.OK);
                response.Headers.Add("Content-Type", "application/json");
                await response.WriteStringAsync(JsonSerializer.Serialize(new
                {
                    success = true,
                    message = "Record updated successfully",
                   
                }));

                return response;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating Dataverse record");
                var errorResponse = req.CreateResponse(HttpStatusCode.InternalServerError);
                await errorResponse.WriteStringAsync(JsonSerializer.Serialize(new
                {
                    success = false,
                    message = "Error updating record",
                    error = ex.Message
                }));
                return errorResponse;
            }

        }

        static void EnsureOperationalDashboardEntityExists(ServiceClient serviceClient)
        {
            const string entityLogicalName = "new_operationaldashboard";
            bool entityExists = false;
            try
            {
                var retrieveEntityRequest = new RetrieveEntityRequest
                {
                    LogicalName = entityLogicalName,
                    EntityFilters = EntityFilters.Entity
                };
                serviceClient.Execute(retrieveEntityRequest);
                entityExists = true;
            }
            catch (Exception)
            {
                entityExists = false;
            }

            if (!entityExists)
            {
                var createEntityRequest = new CreateEntityRequest
                {
                    Entity = new EntityMetadata
                    {
                        SchemaName = "new_OperationalDashboard",
                        DisplayName = new Label("Operational Dashboard", 1033),
                        DisplayCollectionName = new Label("Operational Dashboards", 1033),
                        Description = new Label("Table for operational dashboard data", 1033),
                        OwnershipType = OwnershipTypes.UserOwned,
                        IsActivity = false
                    },
                    PrimaryAttribute = new StringAttributeMetadata
                    {
                        SchemaName = "new_ServiceName",
                        RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.None),
                        MaxLength = 100,
                        FormatName = StringFormatName.Text,
                        DisplayName = new Label("Service Name", 1033),
                        Description = new Label("Name of the service", 1033)
                    }
                };
                serviceClient.Execute(createEntityRequest);

                var statusAttribute = new StringAttributeMetadata
                {
                    SchemaName = "new_ServiceStatus",
                    DisplayName = new Label("Service Status", 1033),
                    MaxLength = 50,
                    RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.None),
                    Description = new Label("Service status", 1033)
                };
                serviceClient.Execute(new CreateAttributeRequest
                {
                    EntityName = "new_operationaldashboard",
                    Attribute = statusAttribute
                });

                var lastUpdatedAttribute = new DateTimeAttributeMetadata
                {
                    SchemaName = "new_LastUpdated",
                    DisplayName = new Label("Last Updated", 1033),
                    RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.None),
                    Format = DateTimeFormat.DateAndTime,
                    Description = new Label("Last update time", 1033)
                };
                serviceClient.Execute(new CreateAttributeRequest
                {
                    EntityName = "new_operationaldashboard",
                    Attribute = lastUpdatedAttribute
                });
            }
        }

        static void UpsertOperationalDashboardRecord(ServiceClient serviceClient, string serviceNameValue, string statusValue, DateTime lastUpdatedValue)
        {
            const string entityLogicalName = "new_operationaldashboard";
            const string serviceNameAttr = "new_servicename";
            const string statusAttr = "new_servicestatus";
            const string lastUpdatedAttr = "new_lastupdated";

            var query = new QueryExpression(entityLogicalName)
            {
                ColumnSet = new ColumnSet(serviceNameAttr, statusAttr, lastUpdatedAttr),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression(serviceNameAttr, ConditionOperator.Equal, serviceNameValue)
                    }
                }
            };

            var results = serviceClient.RetrieveMultiple(query);

            if (results.Entities.Count > 0)
            {
                var existingRecord = results.Entities[0];
                existingRecord[statusAttr] = statusValue;
                existingRecord[lastUpdatedAttr] = lastUpdatedValue;
                serviceClient.Update(existingRecord);
            }
            else
            {
                var newRecord = new Entity(entityLogicalName);
                newRecord[serviceNameAttr] = serviceNameValue;
                newRecord[statusAttr] = statusValue;
                newRecord[lastUpdatedAttr] = lastUpdatedValue;
                serviceClient.Create(newRecord);
            }
        }

     
    }
}
