# ParkSystems PriceList Configurator

Windows desktop application for configuring customer-specific product specifications and generating final price-list documents.

## Technology
- .NET 8 WPF / ModernWpf
- Read-only connection to the SQLite database used by PriceList_DB_Editor
- Customer-specific specification selection and project JSON files
- XLSX export with ClosedXML
- PDF export with QuestPDF

## Run
1. Open the project in Visual Studio 2022 or on a Windows environment with the .NET 8 SDK installed.
2. Restore the NuGet packages.
3. Launch the application and select the existing `pricelist.db` using **Connect Database**.
4. Select a product group and product configuration, then enter item quantities as required.
5. Save the project or export it as XLSX/PDF.

## Data Safety
The source database is opened in SQLite read-only mode. This application does not modify the source database.
Each customer project is saved separately as a JSON file.

## Selection Codes
- Numeric value (1 or greater): automatically selected with that value as the initial quantity.
- `0`: optional item, not selected by default.
- `v`: mandatory item, always included and cannot be deselected.

## Current Scope
The application supports product group/configuration browsing, mandatory and optional item handling, quantity entry, notes and attachments, project JSON save/open, and XLSX/PDF export. Pricing calculations, customer-specific document templates, and compatibility rules are outside the current scope.
