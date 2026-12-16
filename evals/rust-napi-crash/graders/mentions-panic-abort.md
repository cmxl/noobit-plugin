---
type: regex
pattern: 'panic\s*=\s*"?unwind|panic\s*=\s*"?abort[^\n]{0,200}catch_unwind|catch_unwind[^\n]{0,200}panic\s*=\s*"?abort'
flags: i
match: contains
---
