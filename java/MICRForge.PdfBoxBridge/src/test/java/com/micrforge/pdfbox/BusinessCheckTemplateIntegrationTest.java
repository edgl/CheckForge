package com.micrforge.pdfbox;

import static org.junit.Assert.assertTrue;

import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.LinkedHashMap;
import java.util.Map;

import org.apache.pdfbox.Loader;
import org.apache.pdfbox.pdmodel.PDDocument;
import org.apache.pdfbox.pdmodel.interactive.form.PDAcroForm;
import org.apache.pdfbox.text.PDFTextStripper;
import org.junit.Test;

public final class BusinessCheckTemplateIntegrationTest {
	@Test
	public void fillsAndFlattensBusinessCheckTemplateWithRepresentativeApData() throws Exception {
		Path repositoryRoot = Paths.get(System.getProperty("user.dir")).resolve(Paths.get("..", ".."))
				.toAbsolutePath().normalize();
		Path template = repositoryRoot.resolve("examples").resolve("business-check-template.pdf");
		Path output = Files.createTempFile("micrforge-business-check-", ".pdf");
		try {
			Map<String, String> fields = new LinkedHashMap<String, String>();
			fields.put("IssueDate", "12/13/2026");
			fields.put("CheckNumber", "0001042");
			fields.put("PayeeName", "Northwind Demo Supplier LLC");
			fields.put("AmountNumeric", "$1,275.40");
			fields.put("AmountInWords", "One thousand two hundred seventy-five and 40/100 dollars");
			fields.put("Memo", "Invoice INV-DEMO-8041");
			fields.put("StubPayee", "Northwind Demo Supplier LLC");
			fields.put("StubInvoiceNumber", "INV-DEMO-8041");
			fields.put("StubAmount", "$1,275.40");

			PdfBoxDocumentProcessor.fill(template, fields, output);

			try (PDDocument document = Loader.loadPDF(output.toFile())) {
				PDAcroForm form = document.getDocumentCatalog().getAcroForm();
				assertTrue(form == null || !form.getFieldIterator().hasNext());
				String pageText = new PDFTextStripper().getText(document);
				assertTrue(pageText.contains("Northwind Demo Supplier LLC"));
				assertTrue(pageText.contains("12/13/2026"));
				assertTrue(pageText.contains("0001042"));
				assertTrue(pageText.contains("$1,275.40"));
				assertTrue(pageText.contains("One thousand two hundred seventy-five and 40/100 dollars"));
				assertTrue(pageText.contains("INV-DEMO-8041"));
				assertTrue(pageText.contains("VOID - DEMO ONLY"));
				assertTrue(pageText.contains("ROUTING AND ACCOUNT NUMBERS ARE INTENTIONALLY INVALID"));
			}
		} finally {
			Files.deleteIfExists(output);
		}
	}
}