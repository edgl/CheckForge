package com.micrforge.pdfbox;

final class PdfBoxBridgeException extends Exception {
	private final int exitCode;

	PdfBoxBridgeException(int exitCode) {
		this.exitCode = exitCode;
	}

	int getExitCode() {
		return exitCode;
	}
}