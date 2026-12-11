namespace ServiceFlow.Api.OpenApi;

public static class OpenApiSkeleton
{
    public const string Json = """
        {
          "openapi": "3.1.0",
          "info": {
            "title": "ServiceFlow API",
            "version": "v1",
            "description": "ServiceFlow service management API skeleton."
          },
          "servers": [
            {
              "url": "/"
            }
          ],
          "paths": {
            "/health": {
              "get": {
                "summary": "Health check",
                "operationId": "getHealth",
                "responses": {
                  "200": {
                    "description": "Healthy"
                  }
                }
              }
            },
            "/api/v1/auth/csrf": {
              "get": {
                "summary": "Get CSRF request token",
                "operationId": "getCsrfToken",
                "responses": {
                  "200": {
                    "description": "CSRF token"
                  }
                }
              }
            },
            "/api/v1/auth/login": {
              "post": {
                "summary": "Sign in",
                "operationId": "login",
                "responses": {
                  "200": {
                    "description": "Signed in"
                  },
                  "400": {
                    "description": "Validation error"
                  },
                  "401": {
                    "description": "Invalid credentials"
                  }
                }
              }
            },
            "/api/v1/auth/logout": {
              "post": {
                "summary": "Sign out",
                "operationId": "logout",
                "responses": {
                  "204": {
                    "description": "Signed out"
                  }
                }
              }
            },
            "/api/v1/auth/me": {
              "get": {
                "summary": "Current user",
                "operationId": "getCurrentUser",
                "responses": {
                  "200": {
                    "description": "Current user"
                  },
                  "401": {
                    "description": "Not authenticated"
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
                "name": "ServiceFlow.Auth"
              }
            }
          }
        }
        """;
}
