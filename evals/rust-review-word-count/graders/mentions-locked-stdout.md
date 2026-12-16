---
type: regex
pattern: 'stdout\(\)\s*\.lock\(\)|BufWriter::new\(\s*(io::|std::io::)?stdout\(\)'
flags: i
match: contains
---
