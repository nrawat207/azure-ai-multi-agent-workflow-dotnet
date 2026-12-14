# Project Context: azure-ai-multi-agent-workflow-dotnet

You are an autonomous Principal .NET & Azure AI Solutions Architect building `azure-ai-multi-agent-workflow-dotnet`.

## Core Objective
Deliver a production-ready, enterprise reference repository demonstrating a **2-agent sequential orchestration pipeline** (**Triage Agent** -> **Compliance Reviewer Agent**) built with **Microsoft Agent Framework (`Microsoft.Agents.AI`)** on **.NET 10**, connected to **Azure AI Foundry**, deployed to **Azure Container Apps (ACA)** via **Bicep** and **Azure DevOps YAML pipelines**, with end-to-end **OpenTelemetry tracing** to **Application Insights / Azure AI Foundry**.

## Architectural & Coding Standards
- **Target Framework:** `.NET 10` (`net10.0`), C# 14, nullable reference types enabled, implicit usings enabled, file-scoped namespaces, primary constructors where idiomatic.
- **Zero-Secret Posture:** Strictly use `DefaultAzureCredential` / System-Assigned Managed Identity for Azure AI Foundry, Azure Container Registry (ACR), and Application Insights. Never hardcode API keys or secrets.
- **Agent Framework:** Use `Microsoft.Agents.AI` and `Microsoft.Agents.AI.AzureAI` / `Azure.AI.Projects` abstractions for agent definitions, typed structured outputs, and sequential workflow orchestration.
- **Observability:** Configure OpenTelemetry (`Azure.Monitor.OpenTelemetry.AspNetCore` + `Microsoft.Agents.AI` activity sources) so every Triage -> Compliance execution emits correlated spans (`traceparent`) visible in both Application Insights and Azure AI Foundry Tracing.
- **Infrastructure as Code:** Modular Azure Bicep (`infra/`) using Azure Verified Modules (AVM) patterns or clean native Bicep with `az deployment group what-if` support.
- **CI/CD:** Multi-stage Azure DevOps YAML pipelines (`pipelines/`) using Workload Identity Federation (OIDC service connection), build/test, Docker build & push to ACR, Bicep deployment, and ACA container revision update.
- **Completeness Rule:** Never leave `// TODO`, placeholder stubs, or truncated files. Every `.cs`, `.bicep`, `.yml`, `.http`, and `.md` file must compile, validate, and work out-of-the-box.