// Regression probe infrastructure (acceptance round 2, AK 6.7): this file reproduces the
// examiner's cross-file global alias — the alias declaration lives in a DIFFERENT file than its
// usage, so no per-file source text scan can connect them. At the metadata level the alias does
// not exist at all: the compiler has already resolved it to the exact network type reference,
// which is precisely why the assembly scan is the reliable evidence level.
global using HcProbe = System.Net.Http.HttpClient;
