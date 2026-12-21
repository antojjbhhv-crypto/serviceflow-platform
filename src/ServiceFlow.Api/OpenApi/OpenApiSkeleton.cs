namespace ServiceFlow.Api.OpenApi;

public static class OpenApiSkeleton
{
    public const string Json = """
        {
          "openapi": "3.1.0",
          "info": {
            "title": "ServiceFlow API",
            "version": "v1",
            "description": "ServiceFlow service management API. S8.4 complete document: every mapped route is listed; role requirements are exposed via x-allowed-roles; errors use the unified ApiErrorResponse shape."
          },
          "servers": [
            {
              "url": "/"
            }
          ],
          "tags": [
            {
              "name": "appointments",
              "description": "Scheduling"
            },
            {
              "name": "assets",
              "description": "Equipment assets"
            },
            {
              "name": "audit",
              "description": "Audit log"
            },
            {
              "name": "auth",
              "description": "Authentication and session"
            },
            {
              "name": "customers",
              "description": "Customers and contacts"
            },
            {
              "name": "dashboard",
              "description": "Operational dashboard"
            },
            {
              "name": "diagnostics",
              "description": "Diagnostic protocols"
            },
            {
              "name": "equipment",
              "description": "Equipment catalog"
            },
            {
              "name": "estimates",
              "description": "Versioned estimates"
            },
            {
              "name": "notifications",
              "description": "In-system notifications"
            },
            {
              "name": "parts",
              "description": "Spare parts"
            },
            {
              "name": "repair-tasks",
              "description": "Repair tasks"
            },
            {
              "name": "requests",
              "description": "Service requests"
            },
            {
              "name": "reservations",
              "description": "Part reservations"
            },
            {
              "name": "service-requests",
              "description": "Service requests"
            },
            {
              "name": "system",
              "description": "Service metadata (health, OpenAPI)"
            },
            {
              "name": "technicians",
              "description": "Technicians"
            },
            {
              "name": "work-logs",
              "description": "Work time records"
            },
            {
              "name": "work-orders",
              "description": "Work orders"
            },
            {
              "name": "attachments",
              "description": "Attachments"
            }
          ],
          "paths": {
            "/api/v1/appointments": {
              "get": {
                "tags": [
                  "appointments"
                ],
                "summary": "List appointments",
                "operationId": "getAppointments",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/appointments/{id}": {
              "get": {
                "tags": [
                  "appointments"
                ],
                "summary": "Get an appointment by id",
                "operationId": "getAppointmentsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "appointments"
                ],
                "summary": "Update an appointment",
                "operationId": "putAppointmentsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/appointments/{id}/cancel": {
              "post": {
                "tags": [
                  "appointments"
                ],
                "summary": "Cancel an appointment",
                "operationId": "postAppointmentsIdCancel",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets": {
              "get": {
                "tags": [
                  "assets"
                ],
                "summary": "List assets",
                "operationId": "getAssets",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "assets"
                ],
                "summary": "Create an asset",
                "operationId": "postAssets",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets/{id}": {
              "get": {
                "tags": [
                  "assets"
                ],
                "summary": "Get an asset by id",
                "operationId": "getAssetsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "assets"
                ],
                "summary": "Update an asset",
                "operationId": "putAssetsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets/{id}/archive": {
              "post": {
                "tags": [
                  "assets"
                ],
                "summary": "Archive an asset (Administrator only)",
                "operationId": "postAssetsIdArchive",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets/{id}/out-of-service": {
              "post": {
                "tags": [
                  "assets"
                ],
                "summary": "Mark an asset out of service",
                "operationId": "postAssetsIdOutOfService",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets/{id}/retire": {
              "post": {
                "tags": [
                  "assets"
                ],
                "summary": "Retire an asset",
                "operationId": "postAssetsIdRetire",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/assets/{id}/return-to-service": {
              "post": {
                "tags": [
                  "assets"
                ],
                "summary": "Return an asset to service",
                "operationId": "postAssetsIdReturnToService",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/audit": {
              "get": {
                "tags": [
                  "audit"
                ],
                "summary": "List audit logs",
                "operationId": "getAudit",
                "x-allowed-roles": [
                  "Administrator",
                  "Manager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/auth/csrf": {
              "get": {
                "tags": [
                  "auth"
                ],
                "summary": "Issue an antiforgery request token",
                "operationId": "getAuthCsrf",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/api/v1/auth/login": {
              "post": {
                "tags": [
                  "auth"
                ],
                "summary": "Sign in with user name and password (rate limited per IP)",
                "operationId": "postAuthLogin",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/api/v1/auth/logout": {
              "post": {
                "tags": [
                  "auth"
                ],
                "summary": "Sign out the current user",
                "operationId": "postAuthLogout",
                "x-allowed-roles": "authenticated",
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "204": {
                    "description": "No Content"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/auth/me": {
              "get": {
                "tags": [
                  "auth"
                ],
                "summary": "Get the authenticated user and roles",
                "operationId": "getAuthMe",
                "x-allowed-roles": "authenticated",
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers": {
              "get": {
                "tags": [
                  "customers"
                ],
                "summary": "List customers",
                "operationId": "getCustomers",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Create a customer",
                "operationId": "postCustomers",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}": {
              "get": {
                "tags": [
                  "customers"
                ],
                "summary": "Get a customer by id",
                "operationId": "getCustomersId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "customers"
                ],
                "summary": "Update a customer",
                "operationId": "putCustomersId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/archive": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Archive a customer (Administrator only)",
                "operationId": "postCustomersIdArchive",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/contacts": {
              "get": {
                "tags": [
                  "customers"
                ],
                "summary": "List customer contacts",
                "operationId": "getCustomersIdContacts",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Add a customer contact",
                "operationId": "postCustomersIdContacts",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/contacts/{contactId}/deactivate": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Deactivate a customer contact",
                "operationId": "postCustomersIdContactsContactIdDeactivate",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  },
                  {
                    "name": "contactId",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/contacts/{contactId}/primary": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Make a contact primary",
                "operationId": "postCustomersIdContactsContactIdPrimary",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  },
                  {
                    "name": "contactId",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/deactivate": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Deactivate a customer (status INACTIVE)",
                "operationId": "postCustomersIdDeactivate",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/reactivate": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Reactivate a customer (status ACTIVE)",
                "operationId": "postCustomersIdReactivate",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/dashboard": {
              "get": {
                "tags": [
                  "dashboard"
                ],
                "summary": "List dashboards",
                "operationId": "getDashboard",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/diagnostics/{id}": {
              "get": {
                "tags": [
                  "diagnostics"
                ],
                "summary": "Get a diagnostic by id",
                "operationId": "getDiagnosticsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/diagnostics/{id}/finalize": {
              "post": {
                "tags": [
                  "diagnostics"
                ],
                "summary": "Finalize a diagnostic protocol entry",
                "operationId": "postDiagnosticsIdFinalize",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/categories": {
              "get": {
                "tags": [
                  "equipment"
                ],
                "summary": "List equipment categorys",
                "operationId": "getEquipmentCategories",
                "x-allowed-roles": "authenticated",
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Create an equipment category",
                "operationId": "postEquipmentCategories",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/categories/{id}": {
              "get": {
                "tags": [
                  "equipment"
                ],
                "summary": "Get an equipment category by id",
                "operationId": "getEquipmentCategoriesId",
                "x-allowed-roles": "authenticated",
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "equipment"
                ],
                "summary": "Update an equipment category",
                "operationId": "putEquipmentCategoriesId",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/categories/{id}/deactivate": {
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Deactivate an equipment category",
                "operationId": "postEquipmentCategoriesIdDeactivate",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/categories/{id}/reactivate": {
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Reactivate an equipment category",
                "operationId": "postEquipmentCategoriesIdReactivate",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/models": {
              "get": {
                "tags": [
                  "equipment"
                ],
                "summary": "List equipment models",
                "operationId": "getEquipmentModels",
                "x-allowed-roles": "authenticated",
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Create an equipment model",
                "operationId": "postEquipmentModels",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/models/{id}": {
              "get": {
                "tags": [
                  "equipment"
                ],
                "summary": "Get an equipment model by id",
                "operationId": "getEquipmentModelsId",
                "x-allowed-roles": "authenticated",
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "equipment"
                ],
                "summary": "Update an equipment model",
                "operationId": "putEquipmentModelsId",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/models/{id}/deactivate": {
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Deactivate an equipment model",
                "operationId": "postEquipmentModelsIdDeactivate",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/equipment/models/{id}/reactivate": {
              "post": {
                "tags": [
                  "equipment"
                ],
                "summary": "Reactivate an equipment model",
                "operationId": "postEquipmentModelsIdReactivate",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}": {
              "get": {
                "tags": [
                  "estimates"
                ],
                "summary": "Get an estimate by id",
                "operationId": "getEstimatesId",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer",
                  "Dispatcher",
                  "Manager",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/approve": {
              "post": {
                "tags": [
                  "estimates"
                ],
                "summary": "Approve an estimate version",
                "operationId": "postEstimatesIdApprove",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/decline": {
              "post": {
                "tags": [
                  "estimates"
                ],
                "summary": "Decline the repair completely",
                "operationId": "postEstimatesIdDecline",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/items": {
              "post": {
                "tags": [
                  "estimates"
                ],
                "summary": "Add an estimate line item",
                "operationId": "postEstimatesIdItems",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/items/{itemId}": {
              "delete": {
                "tags": [
                  "estimates"
                ],
                "summary": "Remove an estimate line item",
                "operationId": "deleteEstimatesIdItemsItemId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  },
                  {
                    "name": "itemId",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/reject": {
              "post": {
                "tags": [
                  "estimates"
                ],
                "summary": "Reject an estimate version",
                "operationId": "postEstimatesIdReject",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/submit": {
              "post": {
                "tags": [
                  "estimates"
                ],
                "summary": "Submit an estimate version to the customer",
                "operationId": "postEstimatesIdSubmit",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/estimates/{id}/terms": {
              "put": {
                "tags": [
                  "estimates"
                ],
                "summary": "Update estimate terms (currency, tax rate, valid until)",
                "operationId": "putEstimatesIdTerms",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/notifications": {
              "get": {
                "tags": [
                  "notifications"
                ],
                "summary": "List notifications",
                "operationId": "getNotifications",
                "x-allowed-roles": "authenticated",
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/notifications/{id}/read": {
              "post": {
                "tags": [
                  "notifications"
                ],
                "summary": "Mark a notification as read",
                "operationId": "postNotificationsIdRead",
                "x-allowed-roles": "authenticated",
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/parts": {
              "get": {
                "tags": [
                  "parts"
                ],
                "summary": "List parts",
                "operationId": "getParts",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "parts"
                ],
                "summary": "Create a part",
                "operationId": "postParts",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/repair-tasks/{id}": {
              "get": {
                "tags": [
                  "repair-tasks"
                ],
                "summary": "Get a repair task by id",
                "operationId": "getRepairTasksId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "put": {
                "tags": [
                  "repair-tasks"
                ],
                "summary": "Update a repair task",
                "operationId": "putRepairTasksId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/repair-tasks/{id}/cancel": {
              "post": {
                "tags": [
                  "repair-tasks"
                ],
                "summary": "Cancel a repair task (reason required)",
                "operationId": "postRepairTasksIdCancel",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/repair-tasks/{id}/complete": {
              "post": {
                "tags": [
                  "repair-tasks"
                ],
                "summary": "Complete a repair task (assigned Technician only)",
                "operationId": "postRepairTasksIdComplete",
                "x-allowed-roles": [
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/repair-tasks/{id}/start": {
              "post": {
                "tags": [
                  "repair-tasks"
                ],
                "summary": "Start a repair task (assigned Technician only)",
                "operationId": "postRepairTasksIdStart",
                "x-allowed-roles": [
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests": {
              "get": {
                "tags": [
                  "requests"
                ],
                "summary": "List service requests",
                "operationId": "getRequests",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Create a service request",
                "operationId": "postRequests",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer",
                  "Dispatcher"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/accept": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Accept a service request",
                "operationId": "postRequestsIdAccept",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/close": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Close a service request",
                "operationId": "postRequestsIdClose",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/reject": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Reject a service request",
                "operationId": "postRequestsIdReject",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/reopen": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Reopen a closed service request",
                "operationId": "postRequestsIdReopen",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/resolve": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Resolve a service request",
                "operationId": "postRequestsIdResolve",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/start": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Start a service request",
                "operationId": "postRequestsIdStart",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/requests/{id}/triage": {
              "post": {
                "tags": [
                  "requests"
                ],
                "summary": "Triage a service request",
                "operationId": "postRequestsIdTriage",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/reservations": {
              "get": {
                "tags": [
                  "reservations"
                ],
                "summary": "List reservations",
                "operationId": "getReservations",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/reservations/{id}/release": {
              "post": {
                "tags": [
                  "reservations"
                ],
                "summary": "Release a part reservation",
                "operationId": "postReservationsIdRelease",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/service-requests": {
              "post": {
                "tags": [
                  "service-requests"
                ],
                "summary": "Create a service request",
                "operationId": "postServiceRequests",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer",
                  "Dispatcher"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/technicians": {
              "get": {
                "tags": [
                  "technicians"
                ],
                "summary": "List technicians",
                "operationId": "getTechnicians",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-logs/{id}": {
              "get": {
                "tags": [
                  "work-logs"
                ],
                "summary": "Get a work log by id",
                "operationId": "getWorkLogsId",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "List work orders",
                "operationId": "getWorkOrders",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Create a work order",
                "operationId": "postWorkOrders",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/appointments": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Create an appointment for a work order",
                "operationId": "postWorkOrdersIdAppointments",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/cancel": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Cancel a work order",
                "operationId": "postWorkOrdersIdCancel",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/complete": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Complete repair work and send the order to quality check",
                "operationId": "postWorkOrdersIdComplete",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/deliver": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Deliver a completed work order",
                "operationId": "postWorkOrdersIdDeliver",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/diagnosis": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Complete diagnosis with legacy costs",
                "operationId": "postWorkOrdersIdDiagnosis",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/diagnosis/complete": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Complete diagnosis from the final diagnostic protocol",
                "operationId": "postWorkOrdersIdDiagnosisComplete",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/diagnosis/start": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Start diagnosis for a work order",
                "operationId": "postWorkOrdersIdDiagnosisStart",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/diagnostics": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "List diagnostic protocol entries of a work order",
                "operationId": "getWorkOrdersIdDiagnostics",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Add a diagnostic protocol entry",
                "operationId": "postWorkOrdersIdDiagnostics",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/estimate/approve": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Approve the work order estimate (legacy)",
                "operationId": "postWorkOrdersIdEstimateApprove",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/estimate/reject": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Reject the work order estimate (legacy)",
                "operationId": "postWorkOrdersIdEstimateReject",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/estimates": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "List estimate versions of a work order",
                "operationId": "getWorkOrdersIdEstimates",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer",
                  "Dispatcher",
                  "Manager",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Create a draft estimate version",
                "operationId": "postWorkOrdersIdEstimates",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/estimates/latest": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Get the latest estimate version of a work order",
                "operationId": "getWorkOrdersIdEstimatesLatest",
                "x-allowed-roles": [
                  "Administrator",
                  "Customer",
                  "Dispatcher",
                  "Manager",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/quality/fail": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Fail the quality check (requires a rework reason)",
                "operationId": "postWorkOrdersIdQualityFail",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/quality/pass": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Pass the quality check",
                "operationId": "postWorkOrdersIdQualityPass",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/repair-tasks": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "List repair tasks of a work order",
                "operationId": "getWorkOrdersIdRepairTasks",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Add a repair task (optional RepairTask-Key header)",
                "operationId": "postWorkOrdersIdRepairTasks",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  },
                  {
                    "name": "RepairTask-Key",
                    "in": "header",
                    "required": false,
                    "schema": {
                      "type": "string",
                      "minLength": 16,
                      "maxLength": 128
                    },
                    "description": "Optional per-work-order idempotency key for AddRepairTask (same key and same content returns the existing task)."
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/reservations": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Reserve parts for a work order",
                "operationId": "postWorkOrdersIdReservations",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/schedule": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Schedule a work order (legacy body)",
                "operationId": "postWorkOrdersIdSchedule",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/schedule/appointment": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Schedule a work order from an existing appointment",
                "operationId": "postWorkOrdersIdScheduleAppointment",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/start": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Start repair work (also starts rework)",
                "operationId": "postWorkOrdersIdStart",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/work-logs": {
              "get": {
                "tags": [
                  "work-orders"
                ],
                "summary": "List work logs of a work order",
                "operationId": "getWorkOrdersIdWorkLogs",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Manager",
                  "Technician",
                  "WarehouseManager"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/work-logs/start": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Start a work log for the assigned technician",
                "operationId": "postWorkOrdersIdWorkLogsStart",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/work-orders/{id}/work-logs/stop": {
              "post": {
                "tags": [
                  "work-orders"
                ],
                "summary": "Stop the open work log of the assigned technician",
                "operationId": "postWorkOrdersIdWorkLogsStop",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Domain conflict",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/health": {
              "get": {
                "tags": [
                  "system"
                ],
                "summary": "Liveness probe without dependencies (S8.4)",
                "operationId": "getHealth",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/health/live": {
              "get": {
                "tags": [
                  "system"
                ],
                "summary": "Liveness probe without dependencies (S8.4)",
                "operationId": "getHealthLive",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/health/ready": {
              "get": {
                "tags": [
                  "system"
                ],
                "summary": "Readiness probe including the database health check (S8.4)",
                "operationId": "getHealthReady",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/openapi/v1.json": {
              "get": {
                "tags": [
                  "system"
                ],
                "summary": "OpenAPI 3.1 document for the ServiceFlow API (S8.4)",
                "operationId": "getOpenapiV1json",
                "x-allowed-roles": "anonymous",
                "security": [],
                "responses": {
                  "200": {
                    "description": "OK"
                  }
                }
              }
            },
            "/api/v1/attachments": {
              "get": {
                "tags": [
                  "attachments"
                ],
                "summary": "List attachments for an entity",
                "operationId": "getAttachments",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician",
                  "WarehouseManager",
                  "Manager",
                  "Customer"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "tags": [
                  "attachments"
                ],
                "summary": "Upload an attachment (PDF, PNG, JPEG up to 10 MB)",
                "operationId": "uploadAttachment",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician",
                  "Customer"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "201": {
                    "description": "Created"
                  },
                  "404": {
                    "description": "Attachment target not found",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "413": {
                    "description": "Attachment exceeds 10 MB",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "415": {
                    "description": "Unsupported attachment media type",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/attachments/{id}": {
              "get": {
                "tags": [
                  "attachments"
                ],
                "summary": "Get attachment metadata",
                "operationId": "getAttachment",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician",
                  "WarehouseManager",
                  "Manager",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "404": {
                    "description": "Attachment not found",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              },
              "delete": {
                "tags": [
                  "attachments"
                ],
                "summary": "Delete an attachment",
                "operationId": "deleteAttachment",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "204": {
                    "description": "No Content"
                  },
                  "404": {
                    "description": "Attachment not found",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/attachments/{id}/content": {
              "get": {
                "tags": [
                  "attachments"
                ],
                "summary": "Download attachment content",
                "operationId": "downloadAttachmentContent",
                "x-allowed-roles": [
                  "Administrator",
                  "Dispatcher",
                  "Technician",
                  "WarehouseManager",
                  "Manager",
                  "Customer"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "404": {
                    "description": "Attachment not found",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/customers/{id}/anonymize": {
              "post": {
                "tags": [
                  "customers"
                ],
                "summary": "Anonymize an archived customer without deleting audit logs",
                "operationId": "anonymizeCustomer",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": {
                      "type": "string",
                      "format": "uuid"
                    }
                  }
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "404": {
                    "description": "Customer not found",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "409": {
                    "description": "Customer is not archived or already anonymized",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            },
            "/api/v1/audit/retention/purge": {
              "post": {
                "tags": [
                  "audit"
                ],
                "summary": "Purge audit log records older than 24 months",
                "operationId": "purgeExpiredAuditLogs",
                "x-allowed-roles": [
                  "Administrator"
                ],
                "security": [
                  {
                    "cookieAuth": []
                  }
                ],
                "responses": {
                  "200": {
                    "description": "OK"
                  },
                  "400": {
                    "description": "Validation error",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "401": {
                    "description": "Authentication required",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "403": {
                    "description": "Forbidden for the current role",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  },
                  "429": {
                    "description": "Rate limit exceeded",
                    "content": {
                      "application/json": {
                        "schema": {
                          "$ref": "#/components/schemas/ApiErrorResponse"
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "securitySchemes": {
              "cookieAuth": {
                "type": "apiKey",
                "in": "cookie",
                "name": ".AspNetCore.Identity.Application"
              }
            },
            "schemas": {
              "ApiErrorResponse": {
                "type": "object",
                "required": [
                  "error"
                ],
                "properties": {
                  "error": {
                    "type": "object",
                    "required": [
                      "code",
                      "message"
                    ],
                    "properties": {
                      "code": {
                        "type": "string"
                      },
                      "message": {
                        "type": "string"
                      },
                      "traceId": {
                        "type": [
                          "string",
                          "null"
                        ]
                      },
                      "details": {
                        "type": [
                          "object",
                          "null"
                        ],
                        "additionalProperties": {
                          "type": "array",
                          "items": {
                            "type": "string"
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;
}
