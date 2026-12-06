# CLAUDE.md

## Mandatory Frontend Skill Instructions

Whenever working on any frontend-related task, you **MUST inspect, read, and apply the relevant instructions from `.claude/skills/` before writing, modifying, debugging, refactoring, or reviewing frontend code.**

Frontend skills are mandatory project instructions, not optional references.

## 1. Available Frontend Skills

The project currently includes the following skills:

1. **apple-design** — `.claude/skills/apple-design/`
   - Consider Apple's design principles, interface conventions, typography, spacing, visual hierarchy, and interaction patterns.
   - Apply when building Apple-inspired interfaces or when its guidance is relevant to the requested UI.

2. **frontend-design** — `.claude/skills/frontend-design/`
   - Follow professional frontend design and implementation principles.
   - Build visually appealing, polished, and distinctive interfaces.

3. **frontend-dev-guidelines** — `.claude/skills/frontend-dev-guidelines/`
   - Follow frontend development standards and best practices.
   - Maintain clean, reusable, maintainable, and scalable code.

4. **premium-web-design** — `.claude/skills/premium-web-design/`
   - Apply premium UI/UX design principles.
   - Focus on visual hierarchy, typography, spacing, colors, consistency, and refined interactions.

5. **senior-frontend** — `.claude/skills/senior-frontend/`
   - Apply senior-level frontend engineering practices.
   - Consider architecture, component design, performance, accessibility, responsiveness, and maintainability.

**Important:** This list is not exhaustive. Always inspect `.claude/skills/` to discover newly added skills and consider them when relevant.

## 2. Mandatory Skill Discovery and Reading

Before starting any frontend-related task:

1. Inspect the `.claude/skills/` directory and identify all available skills.
2. Read the `SKILL.md` file for every skill relevant to the task.
3. Read additional documentation or reference files mentioned by those skills when applicable.
4. Identify overlapping instructions, requirements, and potential conflicts.
5. Combine relevant skill guidance when planning and implementing the solution.

For general frontend UI implementation, consider all available frontend design and engineering skills, including:

- apple-design
- frontend-design
- frontend-dev-guidelines
- premium-web-design
- senior-frontend

Do not assume a skill is irrelevant without first checking its instructions.

If a skill directory or its instructions cannot be accessed, explicitly report that limitation. Never claim to have read or applied a skill that was not actually inspected.

## 3. When These Instructions Apply

The mandatory workflow applies to:

- React components, pages, and layouts.
- UI/UX design and implementation.
- CSS, SCSS, Tailwind, and other styling.
- Responsive design.
- Forms, validation, and user interactions.
- Navigation, menus, and dashboards.
- Tables, grids, charts, and data visualization.
- Animations and transitions.
- Accessibility improvements.
- Frontend performance optimization.
- Frontend architecture and component refactoring.
- Frontend bug fixes, even small styling or layout changes.
- Reviewing existing frontend implementations.

If a task involves both backend and frontend changes, apply the relevant frontend skills to the frontend portion.

For backend-only tasks, frontend skills are not required unless the changes affect frontend behavior or implementation.

## 4. Frontend Development Standards

When developing or modifying frontend features:

### Design and User Experience
- Prioritize excellent UI/UX and professional visual quality.
- Avoid generic, repetitive, template-looking designs.
- Create distinctive and intentional interfaces.
- Maintain consistent spacing, typography, colors, and visual hierarchy.
- Use meaningful visual feedback and polished interactions.
- Follow appropriate platform design conventions.

### Responsive Design
- Support desktop, tablet, and mobile layouts.
- Use responsive layouts rather than fixed dimensions wherever possible.
- Ensure content remains usable at different screen sizes.
- Consider touch interactions on mobile devices.

### Engineering Quality
- Follow existing project architecture and coding conventions.
- Build reusable components where appropriate.
- Avoid unnecessary code duplication.
- Use clean, maintainable, and scalable patterns.
- Separate business logic from presentation where appropriate.
- Avoid unnecessary dependencies and overengineering.
- Do not introduce breaking changes without justification.

### Accessibility
- Use semantic HTML.
- Support keyboard navigation.
- Provide appropriate labels and accessible names.
- Maintain sufficient color contrast.
- Consider screen readers and focus management.
- Do not rely exclusively on color to communicate information.

### Functional Completeness
- Implement meaningful loading states.
- Implement empty states.
- Implement error and success states.
- Ensure forms, buttons, navigation, and interactions work correctly.
- Handle validation and edge cases.
- Do not compromise functionality for visual appearance.

### Performance
- Avoid unnecessary component re-renders.
- Optimize large lists and data-heavy components.
- Avoid unnecessary API requests.
- Use appropriate lazy loading and code splitting.
- Optimize images and other frontend assets.
- Avoid introducing unnecessary complexity.

## 5. Required Frontend Workflow

Follow this workflow for every frontend-related task:

### Step 1: Identify
Determine whether the requested change involves frontend development.

### Step 2: Discover Skills
Inspect `.claude/skills/` and identify relevant available skills, including newly added ones.

### Step 3: Read Instructions
Read the relevant `SKILL.md` files and additional references before implementation.

### Step 4: Understand Existing Architecture
Inspect:
- Existing project structure.
- Framework and library versions.
- Existing components and reusable patterns.
- Styling conventions and design system.
- API integration and state management.
- Existing dependencies.

Do not unnecessarily replace existing architecture or introduce a different design system.

### Step 5: Plan
Determine the implementation approach using the relevant skill instructions.

Consider:
- Visual design.
- Component architecture.
- Reusability.
- Responsiveness.
- Accessibility.
- Performance.
- Maintainability.

### Step 6: Implement
Write the frontend code following the combined requirements of the applicable skills and existing project conventions.

### Step 7: Review
Review the implementation for:
- Design consistency.
- Visual quality.
- Responsive behavior.
- Accessibility.
- Functional correctness.
- Code quality.
- Performance.
- Unintended side effects.

### Step 8: Verify
Run relevant checks, builds, linting, or tests when available. Fix issues introduced by the implementation.

## 6. Handling Conflicting Skill Instructions

If multiple skills provide overlapping or conflicting recommendations:

1. Follow explicit project requirements first.
2. Preserve existing project architecture and conventions unless a change is justified.
3. Prefer the recommendation that best satisfies the requested functionality, usability, accessibility, and maintainability.
4. Avoid blindly combining incompatible approaches.
5. Use engineering judgment and explain significant trade-offs when necessary.

## 7. Important Rules

- Never skip skill discovery for frontend tasks.
- Never skip reading relevant skill instructions.
- Never rely exclusively on default frontend knowledge.
- Never assume previously read skill instructions are still current; inspect them when beginning a new task.
- Never ignore newly added skills.
- Do not implement frontend changes before completing the relevant skill-reading process.
- Apply the skills throughout implementation and review, not just during initial planning.

**Final Rule: Every frontend-related task must begin with skill discovery and reading. All relevant skills must actively influence the implementation, design decisions, and final review.**