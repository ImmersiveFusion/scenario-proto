// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Package submodule guards the OpenTelemetry proto submodule: its URL must
// be exactly the upstream repository, and the commit it pins must be the
// commit of an upstream release tag (vX.Y.Z, no pre-release).
package submodule

import (
	"bufio"
	"fmt"
	"regexp"
	"sort"
	"strings"
)

// The only submodule this repo may carry.
const (
	WantPath = "third_party/opentelemetry-proto"
	WantURL  = "https://github.com/open-telemetry/opentelemetry-proto.git"
)

var releaseTag = regexp.MustCompile(`^v[0-9]+\.[0-9]+\.[0-9]+$`)
var shaRe = regexp.MustCompile(`^[0-9a-f]{40}$`)

// tagRe is an upstream release tag, the form the submodule's branch key
// takes so Renovate's git-submodules manager works in tag mode.
var tagRe = regexp.MustCompile(`^v[0-9]+\.[0-9]+\.[0-9]+$`)

// Entry is one [submodule] section of .gitmodules.
type Entry struct {
	Name   string
	Path   string
	URL    string
	Branch string
}

// ParseGitmodules reads the subset of git-config syntax that .gitmodules
// uses. It is deliberately strict: an unexpected line is an error, so an
// unusual .gitmodules is looked at by a human.
func ParseGitmodules(text string) ([]Entry, error) {
	var out []Entry
	var cur *Entry
	sc := bufio.NewScanner(strings.NewReader(text))
	line := 0
	for sc.Scan() {
		line++
		s := strings.TrimSpace(sc.Text())
		if s == "" || strings.HasPrefix(s, "#") || strings.HasPrefix(s, ";") {
			continue
		}
		if strings.HasPrefix(s, "[") {
			m := regexp.MustCompile(`^\[submodule "([^"]+)"\]$`).FindStringSubmatch(s)
			if m == nil {
				return nil, fmt.Errorf(".gitmodules line %d: unexpected section %q", line, s)
			}
			out = append(out, Entry{Name: m[1]})
			cur = &out[len(out)-1]
			continue
		}
		if cur == nil {
			return nil, fmt.Errorf(".gitmodules line %d: key outside a [submodule] section", line)
		}
		k, val, ok := strings.Cut(s, "=")
		if !ok {
			return nil, fmt.Errorf(".gitmodules line %d: want key = value", line)
		}
		k, val = strings.ToLower(strings.TrimSpace(k)), strings.TrimSpace(val)
		switch k {
		case "path":
			cur.Path = val
		case "url":
			cur.URL = val
		case "branch":
			cur.Branch = val
		default:
			// update = !cmd and similar keys can run commands; refuse them.
			return nil, fmt.Errorf(".gitmodules line %d: key %q is not allowed", line, k)
		}
	}
	return out, sc.Err()
}

// CheckGitmodules asserts there is exactly one submodule, at WantPath, with
// exactly WantURL, and a branch that names a vX.Y.Z release tag (Renovate's
// tag mode; the caller checks that it is the tag of the pinned commit).
func CheckGitmodules(entries []Entry) error {
	if len(entries) != 1 {
		return fmt.Errorf(".gitmodules: want exactly one submodule (%s), found %d", WantPath, len(entries))
	}
	e := entries[0]
	if e.Path != WantPath {
		return fmt.Errorf(".gitmodules: submodule path is %q, want %q", e.Path, WantPath)
	}
	if e.URL != WantURL {
		return fmt.Errorf(".gitmodules: submodule URL is %q, want exactly %q", e.URL, WantURL)
	}
	if !tagRe.MatchString(e.Branch) {
		return fmt.Errorf(".gitmodules: submodule branch is %q, want the pinned release tag vX.Y.Z (Renovate tag mode)", e.Branch)
	}
	return nil
}

// ParseLsTree returns the commit a gitlink pins, from the output of
// `git ls-tree HEAD <path>`, for example
// "160000 commit <sha>\tthird_party/opentelemetry-proto".
func ParseLsTree(out, path string) (string, error) {
	for _, l := range strings.Split(strings.TrimSpace(out), "\n") {
		meta, p, ok := strings.Cut(l, "\t")
		if !ok || p != path {
			continue
		}
		f := strings.Fields(meta)
		if len(f) != 3 || f[0] != "160000" || f[1] != "commit" || !shaRe.MatchString(f[2]) {
			return "", fmt.Errorf("%s is not a gitlink: %q", path, l)
		}
		return f[2], nil
	}
	return "", fmt.Errorf("%s is not in the tree", path)
}

// ReleaseTagsFor returns the upstream release tags whose commit is sha,
// from the output of `git ls-remote --tags <url>`. For an annotated tag the
// peeled line (refs/tags/X^{}) names the commit; for a lightweight tag the
// plain line does.
func ReleaseTagsFor(lsRemote, sha string) []string {
	commit := map[string]string{}
	peeled := map[string]bool{}
	for _, l := range strings.Split(strings.TrimSpace(lsRemote), "\n") {
		s, ref, ok := strings.Cut(strings.TrimSpace(l), "\t")
		if !ok || !strings.HasPrefix(ref, "refs/tags/") {
			continue
		}
		name := strings.TrimPrefix(ref, "refs/tags/")
		if base, isPeeled := strings.CutSuffix(name, "^{}"); isPeeled {
			commit[base] = s
			peeled[base] = true
			continue
		}
		if !peeled[name] {
			commit[name] = s
		}
	}
	var out []string
	for name, c := range commit {
		if c == sha && releaseTag.MatchString(name) {
			out = append(out, name)
		}
	}
	sort.Strings(out)
	return out
}
