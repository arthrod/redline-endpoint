# Redline API - Development Guide

Document comparison API using .NET 10 + FastEndpoints + Docxodus.

## Quick Reference

```bash
# Run locally
dotnet run

# Test endpoint (JWT required)
curl -X POST http://localhost:9898/api/compare \
  -H "Authorization: Bearer <token>" \
  -F "Original=@original.docx" \
  -F "Modified=@modified.docx" \
  --output redlined.docx

# Build Docker
docker build -t redline-api .
docker run -p 8080:8080 redline-api
```

## Architecture

- **Single endpoint**: `POST /api/compare` - accepts two DOCX files, returns redlined document
- **Core logic**: `Endpoints/Compare/CompareDocumentsEndpoint.cs`
- **Comparison engine**: Docxodus WmlComparer with `SimplifyMoveMarkup = true`
- **Auth**: JWT Bearer required; `/health` is anonymous

## Key Implementation Details

The API currently relies on Docxodus itself rather than a custom `CleanDocument()` pass:

1. **Move operations** → `SimplifyMoveMarkup = true` asks the comparer to emit del/ins instead of move markup
2. **PowerTools namespace / relationship IDs / absolute paths** → not rewritten by the current endpoint

## Testing

```bash
dotnet test RedlineApi.Tests/RedlineApi.Tests.csproj
python3 -m unittest tests/test_qwen_review_workflow.py
```

Sample files `original.docx` and `modified.docx` are included for testing.
