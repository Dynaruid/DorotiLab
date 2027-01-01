// SPDX-License-Identifier: BSD-3-Clause
//! Skia RuntimeEffect output, written by walking Naga's intermediate representation.
//!
//! Adapted from UrivfLab `tools/Urivf.Wgsl/sksl/src/writer.rs` (BSD-3-Clause,
//! Copyright (c) 2026, phantom) for Naga 30 and Doroti's bindings: uniforms and
//! children keep their authored names and order, every member of the uniform block
//! is declared whether the kernel reads it or not, and nothing is rewritten as text.
use crate::definition::{Skia, Usage};
use naga::{
    AddressSpace, BinaryOperator as B, Block, Expression as E, Function, Handle, Literal,
    MathFunction as M, Module, RelationalFunction as R, ResourceBinding, Scalar, Span,
    Statement as S, TypeInner as T, UnaryOperator, VectorSize,
    valid::{FunctionInfo, ModuleInfo},
};
use std::collections::BTreeSet;

type Expr = Handle<E>;
type Func = Handle<Function>;

pub struct Error(pub Span, pub String);
type Result<T> = std::result::Result<T, Error>;

fn fail<T>(at: Span, message: impl Into<String>) -> Result<T> {
    Err(Error(at, message.into()))
}

pub struct Uniform {
    /// The name in the generated SkSL, which is the WGSL member's name.
    pub name: String,
    pub source_name: String,
    /// The SkSL type: float, float2, float3, float4 or a square float matrix.
    pub ty: String,
    /// Byte offset in the WGSL uniform block, padding included.
    pub wgsl_offset: u32,
    /// Index of the first scalar in Skia's contiguous float list.
    pub float_offset: u32,
    pub float_count: u32,
}

pub struct Output {
    pub source: String,
    pub float_count: u32,
    pub wgsl_size: u32,
    pub uniforms: Vec<Uniform>,
    pub children: Vec<String>,
}

/// Names the generated source must not take from the author: SkSL and GLSL ES
/// words, the types and the intrinsics. Generated names begin with an underscore.
const RESERVED: &[&str] = &[
    "abs", "acos", "active", "all", "any", "asin", "asm", "atan", "atomic", "attribute", "bool",
    "bool2", "bool3", "bool4", "blender", "break", "buffer", "case", "cast", "ceil", "centroid",
    "clamp", "class", "colorFilter", "common", "const", "continue", "cos", "cross", "default",
    "degrees", "discard", "distance", "do", "dot", "double", "else", "enum", "equal", "exp",
    "exp2", "extern", "external", "faceforward", "false", "filter", "fixed", "flat", "float",
    "float2", "float2x2", "float3", "float3x3", "float4", "float4x4", "floor", "for", "fract",
    "fromLinearSrgb", "goto", "greaterThan", "greaterThanEqual", "half", "half2", "half2x2",
    "half3", "half3x3", "half4", "half4x4", "highp", "if", "in", "inline", "inout", "input",
    "int", "int2", "int3", "int4", "interface", "invariant", "inverse", "inversesqrt", "layout",
    "length", "lessThan", "lessThanEqual", "log", "log2", "long", "lowp", "main", "mat2", "mat3",
    "mat4", "matrixCompMult", "max", "mediump", "min", "mix", "mod", "namespace", "noinline",
    "noperspective", "normalize", "not", "notEqual", "out", "output", "packed", "partition",
    "patch", "pow", "precision", "public", "radians", "readonly", "reflect", "refract", "return",
    "sample", "sampler", "saturate", "shader", "short", "sign", "sin", "sizeof", "smooth",
    "smoothstep", "sqrt", "static", "step", "struct", "subroutine", "superp", "switch", "tan",
    "template", "this", "toLinearSrgb", "true", "typedef", "uint", "uniform", "union", "unpremul",
    "unsigned", "ushort", "using", "varying", "vec2", "vec3", "vec4", "void", "volatile", "while",
    "writeonly",
];

fn check_name(name: &str, what: &str, at: Span) -> Result<()> {
    if name.starts_with('_')
        || !name.chars().all(|c| c.is_ascii_alphanumeric() || c == '_')
        || name.starts_with("sk_")
        || name.starts_with("gl_")
        || name.contains("__")
        || RESERVED.contains(&name)
    {
        return fail(
            at,
            format!(
                "{what} '{name}' cannot be declared in SkSL: rename it (reserved word, intrinsic, non-ASCII, or a leading underscore, sk_, gl_ or '__')"
            ),
        );
    }
    Ok(())
}

fn type_name(ty: &T, at: Span) -> Result<String> {
    let name = match ty {
        T::Scalar(scalar) | T::Vector { scalar, .. } => match *scalar {
            Scalar::F32 => "float",
            Scalar::I32 => "int",
            Scalar::BOOL => "bool",
            _ => return fail(at, format!("Unsupported SkSL scalar {scalar:?}")),
        },
        T::Matrix {
            columns,
            rows,
            scalar: Scalar::F32,
        } => return Ok(format!("float{}x{}", *columns as u8, *rows as u8)),
        _ => return fail(at, format!("Unsupported SkSL type {ty:?}")),
    };
    Ok(if let T::Vector { size, .. } = ty {
        format!("{name}{}", *size as u8)
    } else {
        name.into()
    })
}

fn zero(ty: &T, at: Span) -> Result<String> {
    let name = type_name(ty, at)?;
    Ok(match ty {
        T::Scalar(Scalar::BOOL) => "false".into(),
        T::Vector {
            scalar: Scalar::BOOL,
            ..
        } => format!("{name}(false)"),
        _ => format!("{name}(0)"),
    })
}

fn function(module: &Module, name: &str, what: &str) -> Result<Func> {
    module
        .functions
        .iter()
        .find(|(_, f)| f.name.as_deref() == Some(name))
        .map(|(h, _)| h)
        .ok_or_else(|| {
            Error(
                Span::UNDEFINED,
                format!("{what} names the WGSL function '{name}', which the module does not define"),
            )
        })
}

fn check_point_function(m: &Module, h: Func) -> Result<()> {
    let f = &m.functions[h];
    let vector = |size| T::Vector {
        size,
        scalar: Scalar::F32,
    };
    if f.arguments.len() != 1
        || m.types[f.arguments[0].ty].inner != vector(VectorSize::Bi)
        || !f
            .result
            .as_ref()
            .is_some_and(|r| m.types[r.ty].inner == vector(VectorSize::Quad))
    {
        return fail(
            m.functions.get_span(h),
            format!(
                "Expected fn {}(point: vec2f) -> vec4f",
                f.name.as_deref().unwrap_or_default()
            ),
        );
    }
    Ok(())
}

fn binding(group: u32, binding: u32) -> Option<ResourceBinding> {
    Some(ResourceBinding { group, binding })
}

/// Child 0 is the engine's input texture; later children follow the frame uniform.
pub fn child_binding(index: usize) -> ResourceBinding {
    ResourceBinding {
        group: 0,
        binding: if index == 0 { 0 } else { index as u32 + 2 },
    }
}

// A child may return transparent decal outside the image. Keep color math in
// the caller: replacing a tinted or multi-tap sample with eval would lose it.
fn check_sample_returns(f: &Function, block: &Block) -> Result<usize> {
    let mut samples = 0;
    for (stmt, &at) in block.span_iter() {
        match stmt {
            S::Block(b) => samples += check_sample_returns(f, b)?,
            S::If { accept, reject, .. } => {
                samples += check_sample_returns(f, accept)?;
                samples += check_sample_returns(f, reject)?;
            }
            S::Return { value: Some(e) } => match f.expressions[*e] {
                E::ImageSample {
                    level,
                    gather: None,
                    offset: None,
                    depth_ref: None,
                    array_index: None,
                    ..
                } if matches!(level, naga::SampleLevel::Auto | naga::SampleLevel::Zero)
                    || matches!(level, naga::SampleLevel::Exact(l) if matches!(f.expressions[l],E::Literal(Literal::F32(0.0)))) =>
                {
                    samples += 1;
                }
                E::ZeroValue(_) => {}
                E::Splat { value, .. }
                    if matches!(f.expressions[value], E::Literal(Literal::F32(0.0))) => {}
                _ => {
                    return fail(
                        at,
                        "A child sample function must return an unmodified level-zero sample or transparent decal",
                    );
                }
            },
            S::Emit(_) | S::Store { .. } | S::Call { .. } => {}
            _ => return fail(at, "Unsupported control flow in a child sample function"),
        }
    }
    Ok(samples)
}

// A child sample function owns the image's coordinate transform and boundary test
// on GPU. Skia supplies that mapping itself via the shader bound to this slot.
// Only the call is replaced, never an arbitrary texture expression.
fn child_adapters(m: &Module, info: &ModuleInfo, config: &Skia, mixed: bool) -> Result<Vec<Func>> {
    let mut adapters = Vec::new();
    for (index, child) in config.children.iter().enumerate() {
        let h = function(m, &child.sample, "skia.children[].sample")?;
        check_point_function(m, h)?;
        let at = m.functions.get_span(h);
        let expected = child_binding(index);
        let invalid = || {
            Error(
                at,
                format!(
                    "Expected child {index} '{}' in {} to return one sample of its own texture_2d<f32> at @group({}) @binding({}) with the sampler at @group(0) @binding(1)",
                    child.name, child.sample, expected.group, expected.binding
                ),
            )
        };
        let samples = &info[h].sampling_set;
        let key = samples.iter().next().ok_or_else(invalid)?;
        let image = &m.global_variables[key.image];
        if check_sample_returns(&m.functions[h], &m.functions[h].body)? != 1
            || samples.len() != 1
            || image.name.as_ref() != Some(&child.name)
            || image.binding.as_ref() != Some(&expected)
            || m.global_variables[key.sampler].binding != binding(0, 1)
            || !matches!(
                m.types[image.ty].inner,
                T::Image {
                    dim: naga::ImageDimension::D2,
                    arrayed: false,
                    class: naga::ImageClass::Sampled {
                        kind: naga::ScalarKind::Float,
                        multi: false
                    }
                }
            )
            || m.global_variables.iter().any(|(g, v)| {
                !info[h][g].is_empty()
                    && g != key.image
                    && g != key.sampler
                    && !(mixed && v.binding == binding(0, 2))
            })
        {
            return Err(invalid());
        }
        check_name(&child.name, "Child", m.global_variables.get_span(key.image))?;
        adapters.push(h);
    }
    Ok(adapters)
}

fn called(block: &Block, out: &mut BTreeSet<Func>) {
    for stmt in block.iter() {
        match stmt {
            S::Call { function, .. } => {
                out.insert(*function);
            }
            S::Block(b) => called(b, out),
            S::If { accept, reject, .. } => {
                called(accept, out);
                called(reject, out);
            }
            S::Loop {
                body, continuing, ..
            } => {
                called(body, out);
                called(continuing, out);
            }
            S::Switch { cases, .. } => {
                for case in cases {
                    called(&case.body, out)
                }
            }
            _ => {}
        }
    }
}

// Naga keeps callees before callers. Traverse backwards once to find the
// closure, then write definitions in dependency order, stopping at adapters.
fn reachable(m: &Module, f: &Function, stop: &[Func]) -> BTreeSet<Func> {
    let mut used = BTreeSet::new();
    called(&f.body, &mut used);
    for (h, f) in m.functions.iter().rev() {
        if used.contains(&h) && !stop.contains(&h) {
            called(&f.body, &mut used);
        }
    }
    used
}

// One effect has one kernel. The pass and Skia may enter it with arguments of
// their own, such as how far a boundary test forgives interpolated coordinates.
fn shares_kernel(
    m: &Module,
    fragment: &Function,
    root: Func,
    used: &BTreeSet<Func>,
    adapters: &[Func],
) -> bool {
    let pass = reachable(m, fragment, &[]);
    pass.contains(&root)
        || used
            .iter()
            .filter(|h| pass.contains(h) && !adapters.contains(h))
            .any(|&h| {
                let calls = reachable(m, &m.functions[h], adapters);
                !adapters.is_empty() && adapters.iter().all(|a| calls.contains(a))
            })
}

/// Every bound resource of a module that asks for Skia output must be one the
/// definition accounts for. `mixed` also admits the GPU frame uniform.
fn check_resources(m: &Module, config: &Skia, mixed: bool) -> Result<()> {
    for (g, v) in m.global_variables.iter() {
        let Some(b) = &v.binding else { continue };
        let child = (0..config.children.len()).any(|i| child_binding(i) == *b);
        let known = child
            || *b == ResourceBinding { group: 0, binding: 1 }
            || *b == ResourceBinding { group: 1, binding: 0 }
            || (mixed && *b == ResourceBinding { group: 0, binding: 2 })
            // The first input and its sampler may stay declared in a childless module.
            || *b == ResourceBinding { group: 0, binding: 0 };
        if !known {
            return fail(
                m.global_variables.get_span(g),
                format!(
                    "Unexpected resource '{}' at @group({}) @binding({}): children use 0/0, then 0/3 and up in the order of skia.children, the sampler 0/1 and the uniform block 1/0",
                    v.name.as_deref().unwrap_or_default(),
                    b.group,
                    b.binding
                ),
            );
        }
    }
    Ok(())
}

pub fn generate(
    m: &Module,
    info: &ModuleInfo,
    config: &Skia,
    fragment: Option<&Function>,
) -> Result<Output> {
    let root = function(m, &config.entry_point, "skia.entryPoint")?;
    let at = m.functions.get_span(root);
    check_point_function(m, root)?;
    let mixed = fragment.is_some();
    check_resources(m, config, mixed)?;
    let adapters = child_adapters(m, info, config, mixed)?;
    if adapters.contains(&root) {
        return fail(at, "skia.entryPoint cannot be a child sample function");
    }
    let mut used = reachable(m, &m.functions[root], &adapters);
    if let Some(f) = fragment
        && !shares_kernel(m, f, root, &used, &adapters)
    {
        return fail(
            at,
            "The WGSL fragment entry point must call the selected Skia function, or one it calls that reads every child: one effect has one kernel",
        );
    }
    let mut source = String::new();
    let mut children = Vec::new();
    for (i, h) in adapters.iter().enumerate() {
        if !used.remove(h) {
            return fail(
                at,
                format!(
                    "Child '{}' is never sampled by {}",
                    config.children[i].name, config.entry_point
                ),
            );
        }
        children.push(config.children[i].name.clone());
    }
    used.insert(root);

    // The uniform block is declared whole and in order. A filter's size, which the
    // runtime fills, stays even when the kernel does not read it.
    let mut uniforms = Vec::new();
    let mut count = 0;
    let mut wgsl_size = 0;
    let mut block = None;
    for (g, v) in m.global_variables.iter() {
        let loc = m.global_variables.get_span(g);
        if v.binding == binding(1, 0) {
            if v.space != AddressSpace::Uniform {
                return fail(loc, "Expected var<uniform> at @group(1) @binding(0)");
            }
            let T::Struct { members, span } = &m.types[v.ty].inner else {
                return fail(loc, "Expected a parameter struct at @group(1) @binding(0)");
            };
            block = Some(g);
            wgsl_size = *span;
            for member in members {
                let ty = &m.types[member.ty].inner;
                let n = match *ty {
                    T::Scalar(Scalar::F32) => 1,
                    T::Vector {
                        size,
                        scalar: Scalar::F32,
                    } => size as u32,
                    T::Matrix {
                        columns,
                        rows,
                        scalar: Scalar::F32,
                    } if columns == rows => columns as u32 * rows as u32,
                    _ => {
                        return fail(
                            loc,
                            format!(
                                "Skia parameter '{}' must be an f32 scalar, vector or square matrix",
                                member.name.as_deref().unwrap_or_default()
                            ),
                        );
                    }
                };
                let kind = type_name(ty, loc)?;
                let Some(name) = member.name.clone() else {
                    return fail(loc, "Skia parameters need names");
                };
                check_name(&name, "Parameter", loc)?;
                if children.contains(&name) || uniforms.iter().any(|u: &Uniform| u.name == name) {
                    return fail(loc, format!("'{name}' names two parameters or children"));
                }
                uniforms.push(Uniform {
                    name: name.clone(),
                    source_name: name,
                    ty: kind,
                    wgsl_offset: member.offset,
                    float_offset: count,
                    float_count: n,
                });
                count += n;
            }
            continue;
        }
        if used.iter().any(|h| {
            m.functions[*h]
                .expressions
                .iter()
                .any(|(_, e)| matches!(e,E::GlobalVariable(id) if *id==g))
        }) {
            return fail(
                loc,
                format!(
                    "Unexpected use of '{}' outside a child sample function: read textures through skia.children and values through the uniform block at 1/0",
                    v.name.as_deref().unwrap_or_default()
                ),
            );
        }
    }
    if config.usage == Usage::ImageFilter && uniforms.first().is_none_or(|u| u.ty != "float2") {
        return fail(
            block.map_or(at, |g| m.global_variables.get_span(g)),
            "An image-filter's uniform block starts with a vec2f, which the runtime fills with the input size",
        );
    }
    // Skia orders uniforms and children separately, each by declaration.
    for uniform in &uniforms {
        source.push_str(&format!("uniform {} {};\n", uniform.ty, uniform.name));
    }
    for child in &children {
        source.push_str(&format!("uniform shader {child};\n"));
    }
    for h in used {
        let mut w = Writer {
            m,
            f: &m.functions[h],
            info: &info[h],
            adapters: &adapters,
            children: &children,
            block,
            out: &mut source,
            temps: BTreeSet::new(),
            at: m.functions.get_span(h),
        };
        w.function(h)?;
    }
    source.push_str(&format!(
        "half4 main(float2 p){{return half4(_f{}(p));}}\n",
        root.index()
    ));
    Ok(Output {
        source,
        float_count: count,
        wgsl_size,
        uniforms,
        children,
    })
}

struct Writer<'a> {
    m: &'a Module,
    f: &'a Function,
    info: &'a FunctionInfo,
    adapters: &'a [Func],
    children: &'a [String],
    block: Option<Handle<naga::GlobalVariable>>,
    out: &'a mut String,
    temps: BTreeSet<Expr>,
    at: Span,
}

fn literal(l: Literal, at: Span) -> Result<String> {
    match l {
        Literal::F32(x) if x.is_finite() => Ok(format!("{x:?}")),
        Literal::I32(x) => Ok(x.to_string()),
        Literal::Bool(x) => Ok(x.to_string()),
        _ => fail(at, format!("Unsupported SkSL literal {l:?}")),
    }
}

fn math(fun: M, at: Span) -> Result<String> {
    match fun {
        M::Abs
        | M::Min
        | M::Max
        | M::Clamp
        | M::Saturate
        | M::Cos
        | M::Sin
        | M::Tan
        | M::Acos
        | M::Asin
        | M::Atan
        | M::Radians
        | M::Degrees
        | M::Ceil
        | M::Floor
        | M::Fract
        | M::Exp
        | M::Exp2
        | M::Log
        | M::Log2
        | M::Pow
        | M::Dot
        | M::Cross
        | M::Distance
        | M::Length
        | M::Normalize
        | M::Reflect
        | M::Refract
        | M::Sign
        | M::Mix
        | M::Step
        | M::SmoothStep
        | M::Sqrt
        | M::InverseSqrt => Ok(format!("{fun:?}").to_ascii_lowercase()),
        M::Atan2 => Ok("atan".into()),
        _ => fail(at, format!("Unsupported SkSL math function {fun:?}")),
    }
}

impl Writer<'_> {
    fn ty(&self, e: Expr) -> &T {
        self.info[e].ty.inner_with(&self.m.types)
    }

    fn constant(&self, e: Expr) -> Result<String> {
        let arena = &self.m.global_expressions;
        let at = arena.get_span(e);
        match &arena[e] {
            E::Literal(l) => literal(*l, at),
            E::Constant(c) => self.constant(self.m.constants[*c].init),
            E::ZeroValue(ty) => zero(&self.m.types[*ty].inner, at),
            E::Compose { ty, components } => {
                let name = type_name(&self.m.types[*ty].inner, at)?;
                let values = components
                    .iter()
                    .map(|&e| self.constant(e))
                    .collect::<Result<Vec<_>>>()?;
                Ok(format!("{name}({})", values.join(",")))
            }
            E::Splat { value, size } => {
                let name = match self.m.global_expressions[*value] {
                    E::Literal(Literal::F32(_)) => "float",
                    E::Literal(Literal::I32(_)) => "int",
                    E::Literal(Literal::Bool(_)) => "bool",
                    _ => return fail(at, "Unsupported constant splat"),
                };
                Ok(format!("{name}{}({})", *size as u8, self.constant(*value)?))
            }
            _ => fail(at, "Unsupported SkSL constant"),
        }
    }

    fn args(&self, args: &[Expr]) -> Result<String> {
        Ok(args
            .iter()
            .map(|&e| self.value(e))
            .collect::<Result<Vec<_>>>()?
            .join(","))
    }

    fn value(&self, e: Expr) -> Result<String> {
        if self.temps.contains(&e) {
            return Ok(format!("_t{}", e.index()));
        }
        let at = self.f.expressions.get_span(e);
        let name = || type_name(self.ty(e), at);
        let val = |e| self.value(e);
        Ok(match self.f.expressions[e] {
            E::Literal(l) => literal(l, at)?,
            E::Constant(c) => self.constant(self.m.constants[c].init)?,
            E::FunctionArgument(i) => format!("_a{i}"),
            E::LocalVariable(v) => format!("_v{}", v.index()),
            E::Load { pointer } => val(pointer)?,
            E::AccessIndex { base, index } => {
                if let E::GlobalVariable(g) = self.f.expressions[base] {
                    let member = match &self.m.types[self.m.global_variables[g].ty].inner {
                        T::Struct { members, .. } if Some(g) == self.block => {
                            members[index as usize].name.clone()
                        }
                        _ => None,
                    };
                    member.ok_or_else(|| {
                        Error(at, "Only members of the uniform block at 1/0 can be read".into())
                    })?
                } else {
                    format!("{}[{index}]", val(base)?)
                }
            }
            E::Swizzle {
                size,
                vector,
                pattern,
            } => {
                let suffix: String = pattern
                    .iter()
                    .take(size as usize)
                    .map(|c| b"xyzw"[*c as usize] as char)
                    .collect();
                format!("{}.{suffix}", val(vector)?)
            }
            E::ZeroValue(_) => zero(self.ty(e), at)?,
            E::Compose { ref components, .. } => format!("{}({})", name()?, self.args(components)?),
            E::Splat { value, .. } => format!("{}({})", name()?, val(value)?),
            E::As {
                expr,
                convert: Some(_),
                ..
            } => format!("{}({})", name()?, val(expr)?),
            E::As { convert: None, .. } => {
                return fail(at, "Unsupported SkSL bit cast");
            }
            E::Unary { op, expr } => {
                let symbol = match op {
                    UnaryOperator::Negate => "-",
                    UnaryOperator::LogicalNot => "!",
                    _ => return fail(at, "Unsupported SkSL bitwise operation"),
                };
                format!("({symbol}{})", val(expr)?)
            }
            E::Binary { op, left, right } => self.binary(op, left, right, at)?,
            E::Select {
                condition,
                accept,
                reject,
            } if matches!(self.ty(condition), T::Scalar(_)) => {
                format!("({}?{}:{})", val(condition)?, val(accept)?, val(reject)?)
            }
            E::Select { .. } => {
                return fail(
                    at,
                    "Unsupported SkSL component-wise select: choose with a scalar condition or mix",
                );
            }
            E::Math {
                fun,
                arg,
                arg1,
                arg2,
                arg3,
            } => {
                let args = [Some(arg), arg1, arg2, arg3]
                    .into_iter()
                    .flatten()
                    .collect::<Vec<_>>();
                format!("{}({})", math(fun, at)?, self.args(&args)?)
            }
            E::Relational { fun, argument } => {
                let T::Vector { size, .. } = self.ty(argument) else {
                    return fail(at, "Expected bool vector");
                };
                let op = match fun {
                    R::All => "&&",
                    R::Any => "||",
                    _ => return fail(at, format!("Unsupported SkSL relational function {fun:?}")),
                };
                let v = val(argument)?;
                let terms = (0..*size as u8)
                    .map(|i| format!("{v}[{i}]"))
                    .collect::<Vec<_>>();
                format!("({})", terms.join(op))
            }
            E::ImageSample { .. } | E::ImageLoad { .. } | E::ImageQuery { .. } => {
                return fail(
                    at,
                    "Unsupported SkSL texture operation: sample a child through its function in skia.children",
                );
            }
            E::Derivative { .. } => return fail(at, "Unsupported SkSL derivative"),
            E::Access { .. } => {
                return fail(at, "Unsupported SkSL dynamic index: use a constant index");
            }
            ref other => return fail(at, format!("Unsupported SkSL expression {other:?}")),
        })
    }

    fn binary(&self, op: B, left: Expr, right: Expr, at: Span) -> Result<String> {
        let symbol = match op {
            B::Add => "+",
            B::Subtract => "-",
            B::Multiply => "*",
            B::Divide => "/",
            B::Equal => "==",
            B::NotEqual => "!=",
            B::Less => "<",
            B::LessEqual => "<=",
            B::Greater => ">",
            B::GreaterEqual => ">=",
            B::LogicalAnd => "&&",
            B::LogicalOr => "||",
            B::Modulo => {
                return fail(
                    at,
                    "Unsupported SkSL operator %: WGSL truncates, so write x - y * floor(x / y) or x - y * trunc(x / y)",
                );
            }
            _ => return fail(at, format!("Unsupported SkSL operator {op:?}")),
        };
        let a = self.value(left)?;
        let b = self.value(right)?;
        // WGSL vector comparisons are component-wise, including equality.
        if let T::Vector { size, .. } = self.ty(left)
            && matches!(
                op,
                B::Less | B::LessEqual | B::Greater | B::GreaterEqual | B::Equal | B::NotEqual
            )
        {
            let n = *size as u8;
            let terms = (0..n)
                .map(|i| format!("{a}[{i}]{symbol}{b}[{i}]"))
                .collect::<Vec<_>>();
            return Ok(format!("bool{n}({})", terms.join(",")));
        }
        // Integer division and bool vectors have no surprises here; shifts and
        // bitwise operators were rejected above.
        Ok(format!("({a}{symbol}{b})"))
    }

    fn function(&mut self, h: Func) -> Result<()> {
        let ty = |t: Handle<naga::Type>| type_name(&self.m.types[t].inner, self.at);
        let result = self
            .f
            .result
            .as_ref()
            .map(|r| ty(r.ty))
            .transpose()?
            .unwrap_or("void".into());
        let args = self
            .f
            .arguments
            .iter()
            .enumerate()
            .map(|(i, a)| Ok(format!("{} _a{i}", ty(a.ty)?)))
            .collect::<Result<Vec<_>>>()?;
        self.out
            .push_str(&format!("{result} _f{}({}){{\n", h.index(), args.join(",")));
        for (v, local) in self.f.local_variables.iter() {
            let at = self.f.local_variables.get_span(v);
            let inner = &self.m.types[local.ty].inner;
            let name = type_name(inner, at)?;
            let init = match local.init {
                Some(e) => self.value(e)?,
                None => zero(inner, at)?,
            };
            self.out
                .push_str(&format!("{name} _v{}={init};\n", v.index()));
        }
        self.block(&self.f.body)?;
        self.out.push_str("}\n");
        Ok(())
    }

    fn temp(&mut self, e: Expr, value: String) -> Result<()> {
        let ty = type_name(self.ty(e), self.f.expressions.get_span(e))?;
        self.out
            .push_str(&format!("{ty} _t{}={value};\n", e.index()));
        self.temps.insert(e);
        Ok(())
    }

    fn block(&mut self, block: &Block) -> Result<()> {
        for (i, (s, &at)) in block.span_iter().enumerate() {
            match s {
                // Materialize at Naga's evaluation point. A later store must not
                // change a load, and both arguments of select have run already.
                S::Emit(range) => {
                    for e in range.clone() {
                        if !matches!(self.ty(e), T::Pointer { .. } | T::ValuePointer { .. }) {
                            self.temp(e, self.value(e)?)?;
                        }
                    }
                }
                S::Block(b) => {
                    self.out.push_str("{\n");
                    self.block(b)?;
                    self.out.push_str("}\n");
                }
                S::If {
                    condition,
                    accept,
                    reject,
                } => {
                    self.out
                        .push_str(&format!("if({}){{\n", self.value(*condition)?));
                    self.block(accept)?;
                    if !reject.is_empty() {
                        self.out.push_str("}else{\n");
                        self.block(reject)?;
                    }
                    self.out.push_str("}\n");
                }
                S::Call {
                    function,
                    arguments,
                    result,
                } => {
                    let args = self.args(arguments)?;
                    let value = match self.adapters.iter().position(|h| h == function) {
                        Some(i) => format!("float4({}.eval({args}))", self.children[i]),
                        None => format!("_f{}({args})", function.index()),
                    };
                    if let Some(e) = result {
                        self.temp(*e, value)?;
                    } else {
                        self.out.push_str(&format!("{value};\n"));
                    }
                }
                S::Store { pointer, value } => self.out.push_str(&format!(
                    "{}={};\n",
                    self.value(*pointer)?,
                    self.value(*value)?
                )),
                S::Return { value: Some(e) } => {
                    self.out.push_str(&format!("return {};\n", self.value(*e)?))
                }
                S::Return { value: None } => self.out.push_str("return;\n"),
                S::Loop {
                    body,
                    continuing,
                    break_if: None,
                } => {
                    let previous = i.checked_sub(1).map(|j| &block[j]);
                    self.counted_loop(at, previous, body, continuing)?;
                }
                S::Break => self.out.push_str("break;\n"),
                S::Continue => self.out.push_str("continue;\n"),
                S::Switch { .. } => return fail(at, "Unsupported SkSL switch, use if/else"),
                S::Loop { .. } => return fail(at, "Unsupported SkSL loop, use a bounded for loop"),
                S::Kill => return fail(at, "Unsupported SkSL discard"),
                _ => return fail(at, "Unsupported SkSL side effect"),
            }
        }
        Ok(())
    }

    // Naga lowers WGSL for loops into an initial store (or a function
    // initializer), a leading guard/break, a body block and a continuing store.
    // Recover only canonical integer loops that SkSL can statically unroll.
    fn counted_loop(
        &mut self,
        at: Span,
        previous: Option<&S>,
        body: &Block,
        continuing: &Block,
    ) -> Result<()> {
        let invalid = || {
            Error(
                at,
                "Unsupported SkSL loop: expected a bounded for loop with constant i32 limits and ++ or --, whose body does not assign the counter".into(),
            )
        };
        let expr = &self.f.expressions;
        let mut parts = body.iter().filter(|s| !matches!(s, S::Emit(_)));
        let Some(S::If {
            condition,
            accept,
            reject,
        }) = parts.next()
        else {
            return Err(invalid());
        };
        let Some(S::Block(inner)) = parts.next() else {
            return Err(invalid());
        };
        if parts.next().is_some() || !accept.is_empty() || !matches!(&reject[..], [S::Break]) {
            return Err(invalid());
        }
        let E::Binary { op, left, right } = expr[*condition] else {
            return Err(invalid());
        };
        let E::Load { pointer } = expr[left] else {
            return Err(invalid());
        };
        let E::LocalVariable(v) = expr[pointer] else {
            return Err(invalid());
        };
        let mut whole = at;
        whole.subsume(self.f.local_variables.get_span(v));
        let counter = |h: Expr| matches!(expr[h], E::LocalVariable(x) if x == v);
        if whole != at || writes(self.f, inner, v) {
            return Err(invalid());
        }
        let mut updates = continuing.iter().filter(|s| !matches!(s, S::Emit(_)));
        let Some(S::Store { pointer: p, value }) = updates.next() else {
            return Err(invalid());
        };
        let E::Binary {
            op: step,
            left: load,
            right: one,
        } = expr[*value]
        else {
            return Err(invalid());
        };
        if updates.next().is_some()
            || !counter(*p)
            || !matches!(expr[load],E::Load{pointer:q} if counter(q))
            || !matches!(expr[one], E::Literal(Literal::I32(1)))
        {
            return Err(invalid());
        }
        let init = match (self.f.local_variables[v].init, previous) {
            (Some(e), _) => e,
            (None, Some(S::Store { pointer: p, value })) if counter(*p) => *value,
            _ => return Err(invalid()),
        };
        let int = |h: Expr| match expr[h] {
            E::Literal(Literal::I32(x)) => Ok(x),
            E::Constant(c) => match self.m.global_expressions[self.m.constants[c].init] {
                E::Literal(Literal::I32(x)) => Ok(x),
                _ => Err(invalid()),
            },
            _ => Err(invalid()),
        };
        let (start, end) = (int(init)?, int(right)?);
        let (cmp, update) = match (op, step) {
            (B::Less, B::Add) => ("<", "++"),
            (B::LessEqual, B::Add) if end < i32::MAX => ("<=", "++"),
            (B::Greater, B::Subtract) => (">", "--"),
            (B::GreaterEqual, B::Subtract) if end > i32::MIN => (">=", "--"),
            _ => return Err(invalid()),
        };
        let id = v.index();
        self.out.push_str(&format!(
            "for(int _i{id}={start};_i{id}{cmp}{end};{update}_i{id}){{\n_v{id}=_i{id};\n"
        ));
        self.block(inner)?;
        self.out.push_str("}\n");
        Ok(())
    }
}

fn writes(f: &Function, block: &Block, v: Handle<naga::LocalVariable>) -> bool {
    block.iter().any(|s| match s {
        S::Store { pointer, .. } => {
            matches!(f.expressions[*pointer], E::LocalVariable(x) if x == v)
        }
        // A callee could only reach the counter through a pointer argument.
        S::Call { arguments, .. } => arguments
            .iter()
            .any(|a| matches!(f.expressions[*a], E::LocalVariable(x) if x == v)),
        S::If { accept, reject, .. } => writes(f, accept, v) || writes(f, reject, v),
        S::Block(b) => writes(f, b, v),
        S::Loop {
            body, continuing, ..
        } => writes(f, body, v) || writes(f, continuing, v),
        _ => false,
    })
}
