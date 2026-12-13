// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Command checks runs the scenario-proto contract checks (departure D14 in docs/requirements.md).
//
//	checks descriptors -descriptors gen/descriptors.binpb   # imports, parity, bans, conventions, go_package
//	checks submodule -repo .                                # .gitmodules URL and release-tag pin
//	checks vectors -manifest conformance/manifest.json      # golden vector manifest and self-check
//
// Every subcommand prints each violation and exits 1 if there is any.
package main

import (
	"flag"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strings"

	"github.com/ImmersiveFusion/scenario-proto/tools/checks/internal/descset"
	"github.com/ImmersiveFusion/scenario-proto/tools/checks/internal/rules"
	"github.com/ImmersiveFusion/scenario-proto/tools/checks/internal/submodule"
	"github.com/ImmersiveFusion/scenario-proto/tools/checks/internal/vectors"
)

func usage() {
	fmt.Fprintln(os.Stderr, "usage: checks descriptors|submodule|vectors [flags]")
	os.Exit(2)
}

func main() {
	if len(os.Args) < 2 {
		usage()
	}
	var problems []string
	switch os.Args[1] {
	case "descriptors":
		fs := flag.NewFlagSet("descriptors", flag.ExitOnError)
		path := fs.String("descriptors", "", "a FileDescriptorSet from `buf build -o`")
		_ = fs.Parse(os.Args[2:])
		files, err := descset.Load(*path)
		if err != nil {
			fail(err)
		}
		problems = rules.All(files).Sorted()
		report("descriptors", fmt.Sprintf("%d files", len(files)), problems)
	case "submodule":
		fs := flag.NewFlagSet("submodule", flag.ExitOnError)
		repo := fs.String("repo", ".", "the repository root")
		offline := fs.Bool("offline", false, "skip the upstream release-tag lookup")
		_ = fs.Parse(os.Args[2:])
		problems = checkSubmodule(*repo, *offline)
		report("submodule", submodule.WantPath, problems)
	case "vectors":
		fs := flag.NewFlagSet("vectors", flag.ExitOnError)
		path := fs.String("manifest", "conformance/manifest.json", "the vector manifest")
		_ = fs.Parse(os.Args[2:])
		m, err := vectors.Load(*path)
		if err != nil {
			fail(err)
		}
		problems = vectors.Validate(m, filepath.Dir(*path))
		report("vectors", fmt.Sprintf("%d vectors", len(m.Vectors)), problems)
	default:
		usage()
	}
	if len(problems) > 0 {
		os.Exit(1)
	}
}

func checkSubmodule(repo string, offline bool) []string {
	text, err := os.ReadFile(filepath.Join(repo, ".gitmodules"))
	if err != nil {
		return []string{err.Error()}
	}
	entries, err := submodule.ParseGitmodules(string(text))
	if err != nil {
		return []string{err.Error()}
	}
	if err := submodule.CheckGitmodules(entries); err != nil {
		return []string{err.Error()}
	}
	out, err := git(repo, "ls-tree", "HEAD", submodule.WantPath)
	if err != nil {
		return []string{err.Error()}
	}
	sha, err := submodule.ParseLsTree(out, submodule.WantPath)
	if err != nil {
		return []string{err.Error()}
	}
	if offline {
		fmt.Printf("submodule: pinned at %s (release-tag lookup skipped)\n", sha)
		return nil
	}
	remote, err := git(repo, "ls-remote", "--tags", submodule.WantURL)
	if err != nil {
		return []string{err.Error()}
	}
	tags := submodule.ReleaseTagsFor(remote, sha)
	if len(tags) == 0 {
		return []string{fmt.Sprintf("submodule: %s pins %s, which is not the commit of any upstream vX.Y.Z release tag", submodule.WantPath, sha)}
	}
	branch := entries[0].Branch
	found := false
	for _, tag := range tags {
		found = found || tag == branch
	}
	if !found {
		return []string{fmt.Sprintf("submodule: .gitmodules branch is %s, but the pinned commit %s is upstream %s; move them together", branch, sha, strings.Join(tags, ", "))}
	}
	fmt.Printf("submodule: pinned at %s = upstream %s = .gitmodules branch\n", sha, strings.Join(tags, ", "))
	return nil
}

func git(repo string, args ...string) (string, error) {
	cmd := exec.Command("git", append([]string{"-C", repo}, args...)...)
	out, err := cmd.Output()
	if err != nil {
		return "", fmt.Errorf("git %s: %w", strings.Join(args, " "), err)
	}
	return string(out), nil
}

func report(name, scope string, problems []string) {
	for _, p := range problems {
		fmt.Fprintln(os.Stderr, "FAIL", p)
	}
	if len(problems) == 0 {
		fmt.Printf("%s: ok (%s)\n", name, scope)
	} else {
		fmt.Fprintf(os.Stderr, "%s: %d violation(s) (%s)\n", name, len(problems), scope)
	}
}

func fail(err error) {
	fmt.Fprintln(os.Stderr, "FAIL", err)
	os.Exit(1)
}
