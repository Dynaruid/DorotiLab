//! Diagnostics that name the authored file, even when the module is assembled from several.
use std::fmt;

pub type Result<T> = std::result::Result<T, Box<dyn std::error::Error>>;

/// A located compiler error in MSBuild's canonical `file(line,column): error CODE: text` form.
#[derive(Debug, Clone)]
pub struct Diagnostic {
    pub code: &'static str,
    pub file: String,
    pub line: u32,
    pub column: u32,
    pub target: Option<String>,
    pub message: String,
    /// Further located notes, already formatted one per line.
    pub notes: Vec<String>,
}

impl fmt::Display for Diagnostic {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(
            f,
            "{}({},{}): error {}: ",
            self.file, self.line, self.column, self.code
        )?;
        if let Some(target) = &self.target {
            write!(f, "[{target}] ")?;
        }
        // One line per diagnostic: MSBuild reads the first line as the error.
        write!(f, "{}", self.message.replace(['\r', '\n'], " "))?;
        for note in &self.notes {
            write!(f, "\n{note}")?;
        }
        Ok(())
    }
}

impl std::error::Error for Diagnostic {}

struct Part {
    path: String,
    start: usize,
    end: usize,
}

/// The module text and the files it was assembled from, in order.
pub struct SourceMap {
    pub text: String,
    parts: Vec<Part>,
}

impl SourceMap {
    pub fn new() -> Self {
        Self {
            text: String::new(),
            parts: Vec::new(),
        }
    }

    /// Appends one file. A missing final newline is added so that a declaration
    /// never continues into the next file.
    pub fn push(&mut self, path: &str, text: &str) {
        let start = self.text.len();
        self.text.push_str(text);
        let end = self.text.len();
        if !text.ends_with('\n') {
            self.text.push('\n');
        }
        self.parts.push(Part {
            path: path.into(),
            start,
            end,
        });
    }

    pub fn single(path: &str, text: String) -> Self {
        let end = text.len();
        Self {
            text,
            parts: vec![Part {
                path: path.into(),
                start: 0,
                end,
            }],
        }
    }

    pub fn main_path(&self) -> &str {
        self.parts.last().map(|p| p.path.as_str()).unwrap_or("")
    }

    /// File, one-based line and one-based column (in UTF-8 bytes) of a module offset.
    pub fn locate(&self, offset: usize) -> (&str, u32, u32) {
        let Some(part) = self
            .parts
            .iter()
            .find(|p| offset < p.end)
            .or(self.parts.last())
        else {
            return ("", 1, 1);
        };
        let offset = offset.clamp(part.start, part.end);
        let before = &self.text.as_bytes()[part.start..offset];
        let line = before.iter().filter(|&&b| b == b'\n').count() as u32 + 1;
        let column = before
            .iter()
            .rposition(|&b| b == b'\n')
            .map_or(before.len(), |i| before.len() - i - 1) as u32
            + 1;
        (&part.path, line, column)
    }

    pub fn at(
        &self,
        span: naga::Span,
        code: &'static str,
        target: Option<&str>,
        message: impl Into<String>,
    ) -> Diagnostic {
        let (file, line, column) = match span.to_range() {
            Some(range) => self.locate(range.start),
            None => (self.main_path(), 1, 1),
        };
        Diagnostic {
            code,
            file: file.into(),
            line,
            column,
            target: target.map(Into::into),
            message: message.into(),
            notes: Vec::new(),
        }
    }

    fn note(&self, span: naga::Span, label: &str) -> Option<String> {
        let range = span.to_range()?;
        let (file, line, column) = self.locate(range.start);
        Some(format!("{file}({line},{column}): note: {label}"))
    }

    pub fn parse_error(&self, error: &naga::front::wgsl::ParseError) -> Diagnostic {
        let mut labels = error.labels();
        let first = labels.next();
        let mut diagnostic = self.at(
            first.map_or(naga::Span::UNDEFINED, |(span, _)| span),
            "DOROTIWGSL002",
            None,
            match first {
                Some((_, label)) if !label.is_empty() => format!("{}: {label}", error.message()),
                _ => error.message().to_string(),
            },
        );
        diagnostic.notes = labels
            .filter_map(|(span, label)| self.note(span, label))
            .collect();
        diagnostic
    }

    pub fn validation_error<E: std::error::Error>(
        &self,
        error: &naga::WithSpan<E>,
        target: Option<&str>,
    ) -> Diagnostic {
        let mut message = error.as_inner().to_string();
        let mut source = std::error::Error::source(error.as_inner());
        while let Some(cause) = source {
            message.push_str(": ");
            message.push_str(&cause.to_string());
            source = cause.source();
        }
        let mut spans = error.spans();
        let first = spans.next();
        let mut diagnostic = self.at(
            first.map_or(naga::Span::UNDEFINED, |(span, _)| *span),
            "DOROTIWGSL002",
            target,
            match first {
                Some((_, label)) if !label.is_empty() => format!("{message} ({label})"),
                _ => message,
            },
        );
        diagnostic.notes = spans
            .filter_map(|(span, label)| self.note(*span, label))
            .collect();
        diagnostic
    }
}

/// An error that belongs to one file as a whole, such as a definition.
pub fn file_error(code: &'static str, file: &str, message: impl Into<String>) -> Diagnostic {
    Diagnostic {
        code,
        file: file.into(),
        line: 1,
        column: 1,
        target: None,
        message: message.into(),
        notes: Vec::new(),
    }
}
