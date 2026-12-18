package com.micrforge.pdfbox;

import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.lang.reflect.Proxy;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.Map;

import javax.print.PrintService;

import org.apache.pdfbox.Loader;
import org.apache.pdfbox.pdmodel.PDDocument;
import org.apache.pdfbox.pdmodel.PDPage;
import org.apache.pdfbox.pdmodel.PDResources;
import org.apache.pdfbox.pdmodel.common.PDRectangle;
import org.apache.pdfbox.pdmodel.font.PDType1Font;
import org.apache.pdfbox.pdmodel.font.Standard14Fonts;
import org.apache.pdfbox.pdmodel.interactive.form.PDAcroForm;
import org.apache.pdfbox.pdmodel.interactive.form.PDCheckBox;
import org.apache.pdfbox.pdmodel.interactive.form.PDTextField;
import org.apache.pdfbox.text.PDFTextStripper;
import org.junit.Test;

public final class PdfBoxDocumentProcessorTest {
	@Test
	public void selectsOnlyAnExactPrinterNameAndRejectsAmbiguousNames() {
		PrintService other = namedPrinter("Office Printer");
		PrintService target = namedPrinter("Check Printer");

		assertSame(target, PdfBoxDocumentProcessor.findPrinter(new PrintService[] { other, target }, "Check Printer"));
		assertNull(PdfBoxDocumentProcessor.findPrinter(new PrintService[] { other, target }, "check printer"));
		assertNull(PdfBoxDocumentProcessor.findPrinter(new PrintService[] { target, namedPrinter("Check Printer") }, "Check Printer"));
	}

	@Test
	public void fillsTextFieldRefreshesAppearanceAndFlattensForm() throws Exception {
		Path directory = Files.createTempDirectory("micrforge-pdfbox-test-");
		Path template = directory.resolve("template.pdf");
		Path filled = directory.resolve("filled.pdf");
		try {
			createTemplate(template);
			Map<String, String> fields = new LinkedHashMap<String, String>();
			fields.put("Payee", "R&D (West) - Café");

			PdfBoxDocumentProcessor.fill(template, fields, filled);

			try (PDDocument document = Loader.loadPDF(filled.toFile())) {
				PDAcroForm form = document.getDocumentCatalog().getAcroForm();
				assertTrue(form == null || !form.getFieldIterator().hasNext());
				String pageText = new PDFTextStripper().getText(document);
				assertTrue(pageText.contains("R&D (West)"));
				assertTrue(pageText.contains("Café"));
			}
		} finally {
			deleteDirectory(directory);
		}
	}

	private static PrintService namedPrinter(String name) {
		return (PrintService) Proxy.newProxyInstance(PrintService.class.getClassLoader(),
				new Class<?>[] { PrintService.class }, (proxy, method, arguments) -> {
					if ("getName".equals(method.getName())) {
						return name;
					}
					return null;
				});
	}

	@Test
	public void rejectsUnknownFieldWithoutProducingOutput() throws Exception {
		Path directory = Files.createTempDirectory("micrforge-pdfbox-test-");
		Path template = directory.resolve("template.pdf");
		Path output = directory.resolve("filled.pdf");
		try {
			createTemplate(template);
			expectExitCode(23, () -> PdfBoxDocumentProcessor.fill(template,
					Collections.singletonMap("Unknown", "value"), output));
			assertFalse(Files.exists(output));
		} finally {
			deleteDirectory(directory);
		}
	}

	@Test
	public void rejectsNonTextFields() throws Exception {
		Path directory = Files.createTempDirectory("micrforge-pdfbox-test-");
		Path template = directory.resolve("template.pdf");
		Path output = directory.resolve("filled.pdf");
		try {
			createTemplate(template);
			expectExitCode(24, () -> PdfBoxDocumentProcessor.fill(template,
					Collections.singletonMap("Approval", "yes"), output));
			assertFalse(Files.exists(output));
		} finally {
			deleteDirectory(directory);
		}
	}

	@Test
	public void rejectsPdfWithoutAcroForm() throws Exception {
		Path directory = Files.createTempDirectory("micrforge-pdfbox-test-");
		Path template = directory.resolve("template.pdf");
		Path output = directory.resolve("filled.pdf");
		try {
			try (PDDocument document = new PDDocument()) {
				document.addPage(new PDPage(PDRectangle.LETTER));
				document.save(template.toFile());
			}
			expectExitCode(22, () -> PdfBoxDocumentProcessor.fill(template,
					Collections.singletonMap("Payee", "value"), output));
			assertFalse(Files.exists(output));
		} finally {
			deleteDirectory(directory);
		}
	}

	private static void createTemplate(Path path) throws IOException {
		try (PDDocument document = new PDDocument()) {
			PDPage page = new PDPage(PDRectangle.LETTER);
			document.addPage(page);
			PDAcroForm form = new PDAcroForm(document);
			document.getDocumentCatalog().setAcroForm(form);
			PDResources resources = new PDResources();
			resources.put(org.apache.pdfbox.cos.COSName.getPDFName("Helv"), new PDType1Font(Standard14Fonts.FontName.HELVETICA));
			form.setDefaultResources(resources);
			form.setDefaultAppearance("/Helv 12 Tf 0 g");

			PDTextField text = new PDTextField(form);
			text.setPartialName("Payee");
			text.getWidgets().get(0).setRectangle(new PDRectangle(72, 700, 300, 24));
			text.getWidgets().get(0).setPage(page);
			page.getAnnotations().add(text.getWidgets().get(0));
			form.getFields().add(text);

			PDCheckBox checkbox = new PDCheckBox(form);
			checkbox.setPartialName("Approval");
			checkbox.getWidgets().get(0).setRectangle(new PDRectangle(72, 650, 16, 16));
			checkbox.getWidgets().get(0).setPage(page);
			page.getAnnotations().add(checkbox.getWidgets().get(0));
			form.getFields().add(checkbox);

			document.save(path.toFile());
		}
	}

	private static void expectExitCode(int expected, CheckedAction action) throws Exception {
		try {
			action.run();
			fail("Expected PDFBox bridge error " + expected);
		} catch (PdfBoxBridgeException exception) {
			assertTrue(expected == exception.getExitCode());
		}
	}

	private static void deleteDirectory(Path path) throws IOException {
		if (!Files.exists(path)) {
			return;
		}
		try (java.util.stream.Stream<Path> files = Files.walk(path)) {
			files.sorted(java.util.Comparator.reverseOrder()).forEach(file -> {
				try {
					Files.delete(file);
				} catch (IOException exception) {
					throw new java.io.UncheckedIOException(exception);
				}
			});
		}
	}

	private interface CheckedAction {
		void run() throws Exception;
	}
}