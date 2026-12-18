package com.micrforge.pdfbox;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.Base64;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

public final class PdfBoxBridgeMain {
	private static final int EXIT_USAGE = 20;
	private static final int EXIT_INVALID_PDF = 21;
	private static final int EXIT_NO_FORM = 22;
	private static final int EXIT_UNKNOWN_FIELD = 23;
	private static final int EXIT_NON_TEXT_FIELD = 24;
	private static final int EXIT_UNSUPPORTED_FORM = 25;
	private static final int EXIT_PRINTER_NOT_FOUND = 26;
	private static final int EXIT_SIMPLEX_UNSUPPORTED = 27;
	private static final int EXIT_PRINT_FAILED = 28;
	private static final int EXIT_PROCESSING_FAILED = 29;

	private PdfBoxBridgeMain() {
	}

	public static void main(String[] args) {
		System.exit(run(args));
	}

	static int run(String[] args) {
		if (args == null || args.length == 0) {
			System.err.println("USAGE");
			return EXIT_USAGE;
		}

		try {
			if ("fill".equals(args[0]) && args.length == 4) {
				Map<String, String> fields = readFields(Paths.get(args[2]));
				PdfBoxDocumentProcessor.fill(Paths.get(args[1]), fields, Paths.get(args[3]));
				return 0;
			}
			if ("print".equals(args[0]) && args.length == 3) {
				PdfBoxDocumentProcessor.print(Paths.get(args[1]), args[2]);
				return 0;
			}
		} catch (PdfBoxBridgeException exception) {
			System.err.println(errorName(exception.getExitCode()));
			return exception.getExitCode();
		} catch (IOException exception) {
			System.err.println("INVALID_PDF_OR_INPUT");
			return EXIT_INVALID_PDF;
		} catch (Exception exception) {
			System.err.println("PROCESSING_FAILED");
			return EXIT_PROCESSING_FAILED;
		}

		System.err.println("USAGE");
		return EXIT_USAGE;
	}

	static Map<String, String> readFields(Path path) throws IOException, PdfBoxBridgeException {
		if (Files.size(path) > 8 * 1024 * 1024) {
			throw new PdfBoxBridgeException(EXIT_USAGE);
		}

		List<String> lines = Files.readAllLines(path, StandardCharsets.UTF_8);
		if (lines.isEmpty() || lines.size() > 1000) {
			throw new PdfBoxBridgeException(EXIT_USAGE);
		}

		Map<String, String> fields = new LinkedHashMap<String, String>();
		long totalValueCharacters = 0;
		for (String line : lines) {
			int separator = line.indexOf('\t');
			if (separator <= 0 || separator != line.lastIndexOf('\t')) {
				throw new PdfBoxBridgeException(EXIT_USAGE);
			}

			String name;
			String value;
			try {
				name = new String(Base64.getDecoder().decode(line.substring(0, separator)), StandardCharsets.UTF_8);
				value = new String(Base64.getDecoder().decode(line.substring(separator + 1)), StandardCharsets.UTF_8);
			} catch (IllegalArgumentException exception) {
				throw new PdfBoxBridgeException(EXIT_USAGE);
			}

			if (name.isEmpty() || name.length() > 256 || value.length() > 16384 || value.indexOf('\0') >= 0 || fields.containsKey(name)) {
				throw new PdfBoxBridgeException(EXIT_USAGE);
			}
			totalValueCharacters += value.length();
			if (totalValueCharacters > 5L * 1024 * 1024) {
				throw new PdfBoxBridgeException(EXIT_USAGE);
			}
			fields.put(name, value);
		}
		return fields;
	}

	private static String errorName(int exitCode) {
		switch (exitCode) {
			case EXIT_INVALID_PDF: return "INVALID_PDF_OR_INPUT";
			case EXIT_NO_FORM: return "ACROFORM_REQUIRED";
			case EXIT_UNKNOWN_FIELD: return "UNKNOWN_FIELD";
			case EXIT_NON_TEXT_FIELD: return "TEXT_FIELDS_ONLY";
			case EXIT_UNSUPPORTED_FORM: return "UNSUPPORTED_FORM";
			case EXIT_PRINTER_NOT_FOUND: return "PRINTER_NOT_FOUND";
			case EXIT_SIMPLEX_UNSUPPORTED: return "SIMPLEX_UNSUPPORTED";
			case EXIT_PRINT_FAILED: return "PRINT_FAILED";
			default: return "PROCESSING_FAILED";
		}
	}
}