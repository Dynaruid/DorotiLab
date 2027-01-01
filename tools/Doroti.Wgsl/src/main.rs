fn main() {
    if let Err(error) = doroti_wgsl::run(std::env::args().skip(1).collect()) {
        // A located diagnostic already has MSBuild's `file(line,column): error CODE:` form.
        match error.downcast_ref::<doroti_wgsl::diag::Diagnostic>() {
            Some(diagnostic) => eprintln!("{diagnostic}"),
            None => eprintln!("error DOROTIWGSL001: {error}"),
        }
        std::process::exit(1);
    }
}
