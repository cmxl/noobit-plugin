---
name: rust-review-word-count
description: "Review of a slow Rust word counter: buffered locked stdout, per-word allocations, hasher choice vs untrusted keys, nondeterministic HashMap order, unwrap, measure in release"
tags: [rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

We ported our Python log-analytics script to Rust to make it faster, but on a 2 GB log it is only about
1.5x faster than Python, and the nightly diff job against the old Python output keeps flagging changes in
the output even when the input file is identical. The tool runs as a CLI on our own log files; the same
counting code will later also run inside our HTTP ingestion service on request bodies from customers.
Please review it and tell us what to change.

```rust
use std::collections::HashMap;
use std::fs::File;
use std::io::{BufRead, BufReader};

fn main() {
    let path = std::env::args().nth(1).unwrap();
    let reader = BufReader::new(File::open(&path).unwrap());
    let mut counts: HashMap<String, usize> = HashMap::new();

    for line in reader.lines() {
        let line = line.unwrap();
        for word in line.split_whitespace() {
            let w = word.to_lowercase();
            if counts.contains_key(&w) {
                *counts.get_mut(&w).unwrap() += 1;
            } else {
                counts.insert(w.clone(), 1);
            }
        }
    }

    let mut top: Vec<(String, usize)> = counts.iter().map(|(k, v)| (k.clone(), *v)).collect();
    top.sort_by(|a, b| b.1.cmp(&a.1));
    for (word, n) in top {
        println!("{word}\t{n}");
    }
}
```

Keep it brief: the changes, each with one line of why.
