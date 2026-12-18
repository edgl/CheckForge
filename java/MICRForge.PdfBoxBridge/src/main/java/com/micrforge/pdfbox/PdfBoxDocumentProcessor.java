package com.micrforge.pdfbox;

import java.awt.print.PrinterException;
import java.awt.print.PrinterJob;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Map;

import javax.print.DocFlavor;
import javax.print.PrintService;
import javax.print.attribute.HashPrintRequestAttributeSet;
import javax.print.attribute.PrintRequestAttributeSet;
import javax.print.attribute.standard.Sides;

import org.apache.pdfbox.Loader;
import org.apache.pdfbox.pdmodel.PDDocument;
import org.apache.pdfbox.pdmodel.interactive.form.PDAcroForm;
import org.apache.pdfbox.pdmodel.interactive.form.PDField;
import org.apache.pdfbox.pdmodel.interactive.form.PDTextField;
import org.apache.pdfbox.printing.PDFPageable;

final class PdfBoxDocumentProcessor {
	private static final int MAXIMUM_TEMPLATE_BYTES = 20 * 1024 * 1024;
	private static final int MAXIMUM_OUTPUT_BYTES = 40 * 1024 * 1024;
	private static final int EXIT_INVALID_PDF = 21;
	private static final int EXIT_NO_FORM = 22;
	private static final int EXIT_UNKNOWN_FIELD = 23;
	private static final int EXIT_NON_TEXT_FIELD = 24;
	private static final int EXIT_UNSUPPORTED_FORM = 25;
	private static final int EXIT_PRINTER_NOT_FOUND = 26;
	private static final int EXIT_SIMPLEX_UNSUPPORTED = 27;
	private static final int EXIT_PRINT_FAILED = 28;

	private PdfBoxDocumentProcessor() {
	}

	static void fill(Path templatePath, Map<String, String> mergeFields, Path outputPath)
			throws IOException, PdfBoxBridgeException {
		if (Files.size(templatePath) < 5 || Files.size(templatePath) > MAXIMUM_TEMPLATE_BYTES) {
			throw new PdfBoxBridgeException(EXIT_INVALID_PDF);
		}

		try (PDDocument document = Loader.loadPDF(templatePath.toFile())) {
			if (document.isEncrypted() || !document.getSignatureDictionaries().isEmpty()) {
				throw new PdfBoxBridgeException(EXIT_UNSUPPORTED_FORM);
			}

			PDAcroForm form = document.getDocumentCatalog().getAcroForm();
			if (form == null || !form.getFieldIterator().hasNext()) {
				throw new PdfBoxBridgeException(EXIT_NO_FORM);
			}
			if (form.hasXFA()) {
				throw new PdfBoxBridgeException(EXIT_UNSUPPORTED_FORM);
			}

			for (Map.Entry<String, String> entry : mergeFields.entrySet()) {
				PDField field = form.getField(entry.getKey());
				if (field == null) {
					throw new PdfBoxBridgeException(EXIT_UNKNOWN_FIELD);
				}
				if (!(field instanceof PDTextField)) {
					throw new PdfBoxBridgeException(EXIT_NON_TEXT_FIELD);
				}
			}

			form.setNeedAppearances(false);
			for (Map.Entry<String, String> entry : mergeFields.entrySet()) {
				form.getField(entry.getKey()).setValue(entry.getValue());
			}
			for (java.util.Iterator<PDField> it = form.getFieldIterator(); it.hasNext();) {
				PDField field = it.next();
				if ("MicrLine".equalsIgnoreCase(field.getPartialName())) {
					field.setValue("");
				}
			}
			form.refreshAppearances();
			form.flatten();
			document.save(outputPath.toFile());
		}

		long outputSize = Files.size(outputPath);
		if (outputSize < 5 || outputSize > MAXIMUM_OUTPUT_BYTES) {
			Files.deleteIfExists(outputPath);
			throw new PdfBoxBridgeException(EXIT_INVALID_PDF);
		}
	}

	static void print(Path pdfPath, String printerName) throws IOException, PdfBoxBridgeException, PrinterException {
		if (printerName == null || printerName.trim().isEmpty() || printerName.indexOf('\0') >= 0 ||
				printerName.indexOf('\r') >= 0 || printerName.indexOf('\n') >= 0) {
			throw new PdfBoxBridgeException(EXIT_PRINTER_NOT_FOUND);
		}
		if (Files.size(pdfPath) < 5 || Files.size(pdfPath) > MAXIMUM_OUTPUT_BYTES) {
			throw new PdfBoxBridgeException(EXIT_INVALID_PDF);
		}

		try (PDDocument document = Loader.loadPDF(pdfPath.toFile())) {
			PrintService service = findPrinter(printerName);
			if (service == null) {
				throw new PdfBoxBridgeException(EXIT_PRINTER_NOT_FOUND);
			}

			PrintRequestAttributeSet attributes = new HashPrintRequestAttributeSet();
			attributes.add(Sides.ONE_SIDED);
			if (!service.isAttributeValueSupported(Sides.ONE_SIDED, DocFlavor.SERVICE_FORMATTED.PAGEABLE, attributes)) {
				throw new PdfBoxBridgeException(EXIT_SIMPLEX_UNSUPPORTED);
			}

			PrinterJob job = PrinterJob.getPrinterJob();
			job.setPrintService(service);
			job.setPageable(new PDFPageable(document));
			job.print(attributes);
		} catch (PrinterException exception) {
			throw new PdfBoxBridgeException(EXIT_PRINT_FAILED);
		}
	}

	private static PrintService findPrinter(String printerName) {
		return findPrinter(PrinterJob.lookupPrintServices(), printerName);
	}

	static PrintService findPrinter(PrintService[] services, String printerName) {
		PrintService found = null;
		for (PrintService service : services) {
			if (printerName.equals(service.getName())) {
				if (found != null) {
					return null;
				}
				found = service;
			}
		}
		return found;
	}
}